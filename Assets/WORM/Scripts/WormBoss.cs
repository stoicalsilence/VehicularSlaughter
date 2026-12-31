using UnityEngine;
using Q3Movement;

/// <summary>One state machine controls the cutter, articulated body and weapons.</summary>
public sealed partial class WormBoss : MultipartBoss
{
    public enum Attack { Eruption, FeedingFrenzy, SeismicSlam, ExcavationBeam, ArtillerySalvo }
    private enum Phase { Tunnel, Warning, Rise, Bend, Windup, Fire, Fall, Recover, Chase, Dive }

    [Header("Assembly")]
    [SerializeField] private string bossName = "WORM";
    [Tooltip("The cutter carries the shared health pool. Rewards and weakpoint zones live on the parts.")]
    public WormSegment head, body, battery, tail;
    [Range(10, 36)] public int segments = 22;
    [Min(2)] public float spacing = 4.45f;
    [Tooltip("Positions counted from the head. Exposed batteries provide missiles until destroyed.")]
    public int[] batterySlots = { 3, 5, 7 };
    [Min(0)] public float damageTransfer = 1;
    [Header("Encounter")]
    public Attack[] pattern = { Attack.Eruption, Attack.FeedingFrenzy, Attack.SeismicSlam,
        Attack.ExcavationBeam, Attack.Eruption, Attack.ArtillerySalvo, Attack.FeedingFrenzy, Attack.ExcavationBeam };
    [Min(25)] public float arrivalDistance = 60;
    [Min(.5f)] public float arrivalWarning = 2.6f, arrivalHold = 1.65f;
    [Min(12)] public float uprightLength = 45;
    [Min(1)] public float riseSpeed = 34, tunnelSpeed = 43, diveSpeed = 31;
    [Min(7)] public float depth = 13;
    [Min(.35f)] public float warningSeconds = 1.35f, bendSeconds = .95f;
    [Range(0, 1)] public float overloadThreshold = .35f;
    [Range(1, 2)] public float overloadSpeed = 1.2f;
    [Header("Breach and dive motion")]
    [Tooltip("Maximum sideways travel in metres. Set to zero for a rigid breach.")]
    [Range(0, 2.5f)] public float swayAmplitude = 1.55f;
    [Tooltip("Waves per second before overload.")]
    [Range(.3f, 1.5f)] public float swayFrequency = .85f;
    [Header("Upright breathing")]
    [Tooltip("Body flex in metres while holding an attack pose.")]
    [Range(0, 2)] public float breathAmplitude = .9f;
    [Min(.5f)] public float breathSeconds = 2.4f;
    [Header("Eruption")]
    [Min(0)] public float leadSeconds = .65f, eruptionDamage = 22;
    [Min(1)] public float eruptionRadius = 7.5f, breachHeight = 17;
    public Vector2 eruptionLaunch = new Vector2(10, 14);
    [Header("Feeding frenzy")]
    [Min(1)] public float chaseSeconds = 5.8f, chaseSpeed = 26, turnRate = 33;
    [Min(0)] public float biteDamage = 30, hitCooldown = 1.35f;
    public Vector2 biteLaunch = new Vector2(18, 8);
    [Header("Submerging")]
    [Min(0)] public float diveDamage = 22;
    public Vector2 diveLaunch = new Vector2(14, 9);
    public GameObject diveFX;
    public AudioClip diveSound;
    [Min(.05f)] public float diveFXScale = .9f;
    [Header("Ground contact")]
    public LayerMask impactLayers = ~0;
    [Min(0)] public float treeImpulse = 2500, crushDamage = 160;
    public Material marker;
    public Color danger = new Color(1, .2f, .033f, .96f);
    public GameObject breachFX, impactFX, explosionFX;
    public ParticleSystem wake, excavation, overloadSmoke;
    public AudioSource motor;
    public AudioClip arrivalSound, rumble, breachSound, biteSound, breakSound, finaleSound;
    [Range(0, 1)] public float volume = .85f;
    [Min(.02f)] public float chainInterval = .105f;

    [Header("Burrowing audio")]
    [Tooltip("Loop of earth and rocks shifting. Clear to disable both soil contact sounds.")]
    public AudioClip burrowLoop;
    [Range(0, 1)] public float burrowVolume = .94f;
    [Tooltip("How much to lower the drive motor as the soil sound grows louder.")]
    [Range(0, 1)] public float motorDucking = .6f;
    [Range(0, 1)] public float surfaceChaseVolume = .62f, trailingSoilVolume = .68f;
    [Min(1)] public float burrowRange = 128;
    [Range(.5f, 1.5f)] public float burrowPitch = 1;
    [Min(.01f)] public float burrowFadeIn = .09f, burrowFadeOut = .24f;
    private AudioSource cutterSoil, tailSoil;
    private float motorVolume;

    [Header("Screen shake")]
    [Min(1)] public float shakeRange = 105;
    [Range(0, 1)] public float warningShake = .12f, breachShake = .36f, diveShake = .3f;
    [Range(0, 1)] public float slamShake = .48f, waveShake = .18f, biteShake = .27f;
    [Range(0, 1)] public float beamShake = .26f, breakShake = .16f, finaleShake = .52f;

    private void Shake(Vector3 origin, float strength)
    {
        if (strength <= 0 || RunOptions.ReducedMotion) return;
        Camera view = interactor ? interactor.ActiveViewCamera : Camera.main;
        if (!view) return;
        float distance = Vector3.Distance(Target, origin);
        float amount = strength * (1 - Mathf.SmoothStep(0, 1, distance / shakeRange));
        if (amount <= 0) return;
        if (view.TryGetComponent(out VehicleOrbitCamera orbit)) orbit.AddGroundShock(amount);
        else if (view.TryGetComponent(out StressReceiver receiver)) receiver.InduceStress(amount);
    }

    private HordeManager horde;
    private Terrain terrain;
    private PlayerHealth player;
    private PlayerVehicleInteractor interactor;
    private CharacterController walker;
    private Q3PlayerController movement;
    private Rigidbody vehicle;
    private WormSegment[] links;
    private WormSpine spine;
    private MoonMortarField rounds;
    private MoonMortarField.GroundDisc warning;
    private Attack attack;
    private Phase phase;
    private bool arrival, defeated, finished, aborted, transferring, overloaded;
    private int patternIndex, nextExplosion;
    private float damageScale, age, clock, duration, turn, nextHit, nextCrush, nextParked;
    private Vector3 site, heading, diveStart, diveAxis, diveEnd;
    private Vector3 swayAxis, previousDiveTip;
    private Vector3 breathBow, breathLift;
    private float swayPhase, swayWeight;
    private float drawRemaining, drawSpeed, diveImpactTime;
    private bool enteredSoil, diveHit, diveHitParked;
    private float Pace => overloaded ? overloadSpeed : 1;
    private CarController Occupied => interactor && interactor.IsInVehicle ? interactor.currentCarController : null;
    private Vector3 Target => Occupied ? Occupied.transform.position : player.transform.position;
    private Vector3 Velocity => Flat(Occupied && vehicle ? vehicle.velocity :
        walker && walker.enabled ? walker.velocity : Vector3.zero);
    private Vector3 Centre => Occupied ? Target + Vector3.up * .8f :
        walker && walker.enabled ? walker.bounds.center : Target + Vector3.up * .9f;
    internal DestructibleEnemyStructure Head => links[0].armour;
    public override string DisplayName => bossName;
    public override bool IsDefeated => defeated;
    public override bool IsFinished => finished;
    internal override DestructibleEnemyStructure HealthPool => links != null && links[0] ? Head : null;
    public override Transform AutomaticTarget => TargetFrom(Target, float.PositiveInfinity);

    public override Transform TargetFrom(Vector3 origin, float range)
    {
        if (defeated || aborted || links == null) return null;
        float limit = range * range;
        Transform result = null;
        for (int i = 0; i < links.Length; i++)
        {
            var target = links[i].Target;
            if (!target || !target.IsTargetable) continue;
            float sq = (target.transform.position - origin).sqrMagnitude;
            if (sq > limit) continue;
            if (i == 0) return target.transform;
            result = target.transform;
            limit = sq;
        }
        return result;
    }

    public override bool TryInitialize(HordeManager manager, PlayerHealth target, float healthMultiplier, float damageMultiplier)
    {
        if (!manager || !target || !manager.TarotTerrain || !manager.TarotTerrain.terrain ||
            !head || !body || !battery || !tail || !marker || !rocket || !head.armour ||
            !head.muzzle || pattern == null || pattern.Length == 0) return false;
        horde = manager;
        terrain = manager.TarotTerrain.terrain;
        player = target;
        damageScale = damageMultiplier;
        walker = target.GetComponent<CharacterController>();
        movement = target.GetComponent<Q3PlayerController>();
        interactor = target.GetComponent<PlayerVehicleInteractor>();
        if (manager.TarotVehicle) vehicle = manager.TarotVehicle.GetComponent<Rigidbody>();
        if (vehicle) chassis = vehicle.GetComponentsInChildren<Collider>(true);
        rounds = new MoonMortarField(manager, player, 24, 28);
        arrival = true;
        Camera view = interactor ? interactor.ActiveViewCamera : Camera.main;
        heading = Direction(view ? view.transform.forward : player.transform.forward, Vector3.forward);
        if (!FindSite(Target, heading, Mathf.Max(30, arrivalDistance), out site)) return false;
        heading = Direction(Target - site, -heading);
        if (!rounds.TryGround(site - heading * 66, 6, out Vector3 start)) return false;
        start -= Vector3.up * depth;
        spine = new WormSpine(start, Mathf.Max(segments * spacing, uprightLength) + 10);
        links = new WormSegment[segments];
        for (int i = 0; i < segments; i++)
        {
            WormSegment prefab = i == 0 ? head : i == segments - 1 ? tail :
                System.Array.IndexOf(batterySlots, i) >= 0 ? battery : body;
            links[i] = Instantiate(prefab, start, Quaternion.identity, transform);
            links[i].Bind(this, horde, healthMultiplier, i == 0);
        }
        InitWeapons();
        if (burrowLoop)
        {
            cutterSoil = CreateSoilSource("Burrowing cutter");
            tailSoil = CreateSoilSource("Burrowing tail");
        }
        if (motor)
        {
            motorVolume = motor.volume;
            motor.gameObject.AddComponent<MoonMortarPauseAudio>().Bind(motor);
            motor.Play();
        }
        if (arrivalSound) AudioManager.Play2D(arrivalSound, volume * .68f, .68f);
        Set(Phase.Tunnel);
        return true;
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    private static Vector3 Direction(Vector3 v, Vector3 fallback)
    {
        v.y = 0;
        return v.sqrMagnitude > .001f ? v.normalized : fallback;
    }
    private Vector3 Ground(Vector3 p)
    {
        p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
        return p;
    }

    // Prefer a clear patch in view. Trees can be uprooted, structures cannot.
    private bool FindSite(Vector3 around, Vector3 preferred, float range, out Vector3 chosen)
    {
        chosen = default;
        for (int i = 0; i < (range > 0 ? 32 : 1); i++)
        {
            float angle = (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 11.25f;
            Vector3 p = around + Quaternion.AngleAxis(angle, Vector3.up) * preferred * range;
            if (!horde.TarotTerrain.IsInsidePlayableArea(p, 9)) continue;
            p = Ground(p);
            if (arrival && (Flat(p - Target).magnitude < 28 || vehicle && Flat(p - vehicle.position).magnitude < 24)) continue;
            if (!ClearSite(p)) continue;
            chosen = p;
            return true;
        }
        return false;
    }

    private void Set(Phase next, float seconds = 0)
    {
        phase = next;
        clock = 0;
        duration = seconds;
    }

    private void Plan()
    {
        arrival = false;
        // Only path length travelled below the soil can be counted towards
        // clearing the last exposed link before the next breach.
        drawRemaining = links.Length * spacing;
        attack = pattern[patternIndex++ % pattern.Length];
        if (attack == Attack.ArtillerySalvo && !HasBatteries()) attack = Attack.SeismicSlam;
        Vector3 focus = Target + Vector3.ClampMagnitude(Velocity * leadSeconds, 18);
        Vector3 preferred = Direction(Velocity, Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward);
        float slamDistance = horde.TarotTerrain.IsInsidePlayableArea(focus, 14) ? uprightLength * .86f : uprightLength + 3;
        float distance = attack == Attack.SeismicSlam ? slamDistance :
            attack == Attack.FeedingFrenzy ? 38 : attack == Attack.Eruption ? 0 : 55;
        if (!FindSite(focus, preferred, distance, out site) &&
            !FindSite(Target, preferred, Mathf.Max(14, distance), out site))
            rounds.TryGround(Target, 10, out site);
        heading = Direction(Target - site, preferred);
        Set(Phase.Tunnel);
    }

    public override void ManagedTick(float dt)
    {
        if (aborted || finished || dt <= 0 || !player || !horde.IsRunning) return;
        age += dt;
        if (defeated) { TickDeath(dt); return; }
        rounds.Tick(dt);
        if (defeated || aborted) return;
        if (!overloaded && HealthFraction < overloadThreshold)
        {
            overloaded = true;
            if (overloadSmoke) overloadSmoke.Play();
            Play(breakSound, spine.Tip);
        }
        // Keep terrain and steering samples stable during large frame steps.
        float remaining = dt;
        while (remaining > 0 && !aborted && !defeated)
        {
            float step = Mathf.Min(.0333f, remaining);
            remaining -= step;
            clock += step;
            swayPhase += step * Pace * swayFrequency * (2 * Mathf.PI);
            bool flowing = phase == Phase.Rise || phase == Phase.Dive ||
                (enteredSoil && (phase == Phase.Tunnel || phase == Phase.Warning));
            swayWeight = Mathf.MoveTowards(swayWeight, flowing ? 1 : 0, step / .45f);
            Move(step);
        }
        if (aborted || defeated) return;
        ramPart = null;
        MoveLinks(dt);
        if (!ramPart) rammed = false;
        else if (!rammed && ramPart.IsTargetable && horde.TarotVehicle)
            rammed = horde.TarotVehicle.TryRamBoss(ramPart, ramPoint, ramNormal);
        if (aborted || defeated) return;
        TickWeapons(dt);
        if (!aborted && !defeated) TickContacts();
    }

    private void Move(float dt)
    {
        switch (phase)
        {
            case Phase.Tunnel:
                if (!arrival && attack == Attack.Eruption)
                {
                    Vector3 predicted = Target + Vector3.ClampMagnitude(Velocity * leadSeconds, 18);
                    if (rounds.TryGround(predicted, 5.6f, out Vector3 p) && ClearSite(p)) site = p;
                }
                Vector3 below = site - Vector3.up * depth;
                Vector3 next = Vector3.MoveTowards(spine.Tip, below, tunnelSpeed * Pace * dt);
                Vector3 buried = Ground(next) - Vector3.up * depth;
                drawRemaining = Mathf.Max(0, drawRemaining - Vector3.Distance(spine.Tip, buried));
                spine.Advance(buried);
                if (Flat(next - below).sqrMagnitude < .01f || clock > 9)
                {
                    site = Ground(spine.Tip);
                    if (arrival && Flat(site - Target).magnitude < 25 &&
                        FindSite(Target, heading, arrivalDistance, out Vector3 alternate))
                    {
                        site = alternate;
                        clock = 0;
                        break;
                    }
                    warning = Disc(site, !arrival && attack == Attack.Eruption ? eruptionRadius : 5, "WORM breach");
                    Play(rumble, site);
                    Shake(site, warningShake);
                    Set(Phase.Warning, arrival ? arrivalWarning : warningSeconds);
                    drawSpeed = Mathf.Max(tunnelSpeed * Pace, drawRemaining / duration);
                }
                break;
            case Phase.Warning:
                // Short tunnels (especially an eruption right after a dive)
                // leave most of the body exposed when the head stops.
                if (drawRemaining > 0)
                {
                    float draw = clock >= duration ? drawRemaining : Mathf.Min(drawRemaining, dt * drawSpeed);
                    spine.DrawIn(draw);
                    drawRemaining -= draw;
                }
                warning.Update(clock / duration, danger, .22f, false);
                if (clock < duration) break;
                // A fast driver can reach the arrival point during the warning.
                if (arrival && (Flat(site - Target).magnitude < 12 ||
                    vehicle && Flat(site - vehicle.position).magnitude < 9) &&
                    FindSite(Target, heading, arrivalDistance, out Vector3 safer))
                {
                    warning.Dispose();
                    warning = null;
                    site = safer;
                    Set(Phase.Tunnel);
                    break;
                }
                heading = Direction(Target - site, heading);
                swayAxis = Vector3.Cross(Vector3.up, heading);
                Set(Phase.Rise);
                break;
            case Phase.Rise:
                Rise(dt);
                break;
            case Phase.Bend:
            case Phase.Windup:
            case Phase.Fire:
            case Phase.Fall:
                Upright(dt);
                break;
            case Phase.Chase:
                Vector3 wanted = Direction(Target + Velocity * .28f - spine.Tip, heading);
                float angle = Vector3.SignedAngle(heading, wanted, Vector3.up);
                heading = Quaternion.AngleAxis(Mathf.Clamp(angle, -dt * turnRate, dt * turnRate), Vector3.up) * heading;
                Vector3 step = spine.Tip + heading * (chaseSpeed * Pace * dt * Mathf.Lerp(.55f, 1, clock));
                if (!horde.TarotTerrain.IsInsidePlayableArea(step, 2.8f) || clock >= duration)
                    Dive();
                else spine.Advance(Ground(step) + Vector3.up * (1.55f + Mathf.Sin(clock * 4) * .5f));
                break;
            case Phase.Recover:
                if (clock >= duration) Dive();
                break;
            case Phase.Dive:
                TickDive();
                break;
        }
    }

    private void Rise(float dt)
    {
        bool chase = !arrival && attack == Attack.FeedingFrenzy;
        float length = chase ? 1.55f : !arrival && attack == Attack.Eruption ? breachHeight : uprightLength;
        float lift = Mathf.Min(length, spine.Tip.y - site.y + riseSpeed * Pace * dt);
        Vector3 p = site + Vector3.up * lift;
        if (chase) p += heading * (Mathf.InverseLerp(-depth, length, lift) * 8);
        spine.Advance(p);
        if (lift >= -2.6f && warning != null)
        {
            warning.Dispose();
            warning = null;
            Burst(breachFX, site, 1);
            Play(breachSound, site);
            Shake(site, breachShake);
            if (!arrival && attack == Attack.Eruption) Blast(site, eruptionRadius, eruptionDamage, eruptionLaunch);
            if (aborted || defeated) return;
        }
        if (lift < length) return;
        if (chase)
        {
            Play(biteSound, p);
            Set(Phase.Chase, chaseSeconds);
        }
        else if (!arrival && attack == Attack.Eruption) Dive();
        else
        {
            turn = 0;
            heading = Direction(Target - site, heading);
            Set(Phase.Bend, bendSeconds);
        }
    }

    private void Dive()
    {
        StopAttack();
        diveStart = spine.Tip;
        float height = Mathf.Max(0, diveStart.y - Ground(diveStart).y);
        float reach = Mathf.Clamp(height + 16, 16, 47);
        Vector3 forward = Direction(diveStart - spine.Sample(1), heading);
        // Turn back into the map if a vertical breach is next to a wall.
        if (height > 6 && !horde.TarotTerrain.IsInsidePlayableArea(diveStart + forward * 12, 4))
            forward = Direction(terrain.transform.position + terrain.terrainData.size * .5f - diveStart, -forward);
        rounds.TryGround(diveStart + forward * reach, 4, out diveEnd);
        diveEnd -= Vector3.up * depth;
        // A short eruption rolls straight into its dive without settling first.
        if (phase != Phase.Rise) swayAxis = Vector3.Cross(Vector3.up, forward);
        previousDiveTip = SwayPoint(0);
        Vector3 tangent = (diveStart - spine.Sample(1)).normalized;
        diveAxis = diveStart + tangent * (reach * .64f);
        if (rounds.TryGround(diveAxis, 3, out Vector3 clamped))
            diveAxis = new Vector3(clamped.x, diveAxis.y, clamped.z);
        Set(Phase.Dive, (Vector3.Distance(diveStart, diveEnd) + reach * .28f) / (diveSpeed * Pace));
        enteredSoil = diveHit = diveHitParked = false;
        // A plunge from overhead can land almost on top of a stationary player.
        // Mark the surface crossing, not the end of the curve deep underground.
        float low = 0, high = 1;
        for (int i = 0; i < 10; i++)
        {
            float t = (low + high) * .5f;
            Vector3 p = DivePoint(t);
            if (p.y > Ground(p).y) low = t;
            else high = t;
        }
        diveImpactTime = high * duration;
        if (diveImpactTime > .6f)
            warning = Disc(Ground(DivePoint(high)), links[0].radius, "WORM dive");
    }

    private Vector3 DivePoint(float t) => Vector3.Lerp(Vector3.Lerp(diveStart, diveAxis, t),
        Vector3.Lerp(diveAxis, diveEnd, t), t);

    private void TickDive()
    {
        Vector3 to = DivePoint(clock / duration);
        spine.Advance(to);
        if (!enteredSoil)
        {
            if (clock < diveImpactTime) warning?.Update(clock / diveImpactTime, danger, .18f, false);
            else
            {
                enteredSoil = true;
                warning?.Dispose();
                warning = null;
                Vector3 entry = Ground(DivePoint(diveImpactTime / duration));
                Burst(diveFX, entry, diveFXScale);
                Play(diveSound, entry);
                Shake(entry, diveShake);
            }
        }
        Vector3 tip = SwayPoint(0);
        if (tip.y <= previousDiveTip.y) DiveContact(previousDiveTip, tip);
        previousDiveTip = tip;
        if (!defeated && !aborted && clock >= duration) Plan();
    }

    // The trunk expands first and the neck follows. Blend out before the
    // hammer lands or the cutter starts its next dive.
    private void UpdateBreath()
    {
        breathBow = breathLift = Vector3.zero;
        if (breathAmplitude <= 0) return;
        float weight;
        switch (phase)
        {
            case Phase.Bend: weight = clock / duration; break;
            case Phase.Windup:
            case Phase.Fire: weight = 1; break;
            case Phase.Fall: weight = 1 - clock / duration; break;
            case Phase.Recover:
                if (!arrival && attack == Attack.SeismicSlam) return;
                weight = (duration - clock) / .45f;
                break;
            default: return;
        }
        float strength = Mathf.SmoothStep(0, breathAmplitude, weight);
        float cycle = age * (2 * Mathf.PI / breathSeconds);
        Vector3 side = Vector3.Cross(Vector3.up, heading);
        breathBow = (side * Mathf.Sin(cycle) + heading * (.4f * Mathf.Cos(cycle))) * strength;
        if (attack != Attack.ExcavationBeam)
            breathLift = (side * .45f + Vector3.up * .42f - heading * .52f) * (strength * Mathf.Sin(cycle - .8f));
    }

    // Sample the same wave for joint positions and tangents. Keep it out of the
    // stored tunnel so the planted base and the next attack retain their aim.
    private Vector3 LinkPoint(float back)
    {
        Vector3 p = SwayPoint(back);
        if (back >= uprightLength) return p;
        // Leave the first two metres straight so the beam muzzle and its
        // direction stay fixed while the middle of the spine bows.
        float t = Mathf.InverseLerp(2, uprightLength, back);
        return p + breathBow * (4 * t * (1 - t)) + breathLift * Mathf.SmoothStep(1, 0, t);
    }

    private Vector3 SwayPoint(float back)
    {
        Vector3 p = spine.Sample(back);
        if (swayWeight <= 0 || swayAmplitude <= 0) return p;
        float height = p.y - Ground(p).y;
        if (height <= -3) return p;
        // Pin the cutter at the warning circle. Low trailing links can still
        // wriggle as they feed into the soil after a chase or slam.
        float lag = Mathf.Max(0, back) / spacing;
        float low = Mathf.SmoothStep(0, .32f, lag / 3) * Mathf.SmoothStep(0, 1, (height + 3) / 5);
        float exposure = Mathf.SmoothStep(low, 1, (height - 3) / 12);
        float strength = Mathf.SmoothStep(0, swayAmplitude, swayWeight);
        return p + swayAxis * (strength * exposure * Mathf.Sin(swayPhase - lag * .6f));
    }

    private void MoveLinks(float dt)
    {
        UpdateBreath();
        bool trailing = enteredSoil && (phase == Phase.Dive || phase == Phase.Tunnel || phase == Phase.Warning);
        bool digging = false;
        Vector3 soil = site, previous = spine.Tip;
        float previousHeight = 0;
        for (int i = 0; i < links.Length; i++)
        {
            float back = spacing * i;
            Vector3 p = LinkPoint(back);
            Vector3 axis = LinkPoint(back - 1.7f) - LinkPoint(back + 1.7f);
            if (axis.sqrMagnitude < .001f) axis = heading;
            float ground = Ground(p).y;
            // Follow the moving seam between the buried cutter and the first
            // exposed link. Stop throwing dirt when the tail clears the hole.
            if (trailing && !digging)
            {
                float height = p.y - ground;
                if (height >= 0)
                {
                    // Interpolate across the joint so the emitter doesn't jump
                    // a full segment length each time a ring disappears.
                    soil = Ground(Vector3.Lerp(previous, p, Mathf.InverseLerp(previousHeight, height, 0)));
                    digging = true;
                }
                else if (i == links.Length - 1 && height >= -links[i].radius)
                {
                    soil = new Vector3(p.x, ground, p.z);
                    digging = true;
                }
                previous = p;
                previousHeight = height;
            }
            if (i > 0 && links[i].Riding(movement) && (p.y < ground + .5f || phase == Phase.Fall))
            {
                movement.DetachMovingPlatform();
                player.TryApplyChunkyLaunch(Direction(axis, heading) * 9 + Vector3.up * 9);
            }
            links[i].Pose(p, axis.normalized, heading, ground, dt);
        }
        bool open = phase == Phase.Chase || phase == Phase.Bend || phase == Phase.Windup ||
            phase == Phase.Fire || phase == Phase.Recover;
        links[0].AnimateHead(dt, open ? 1 : 0, (phase == Phase.Chase || phase == Phase.Fire ? 2 : 1) * Pace);
        Vector3 groundPoint = Ground(spine.Tip);
        UpdateBurrowing(dt, groundPoint, soil, digging);
        if (motor)
        {
            motor.transform.position = spine.Tip.y < groundPoint.y ? groundPoint : spine.Tip;
            motor.pitch = (open ? 1.1f : .76f) * Pace;
        }
        if (overloadSmoke) overloadSmoke.transform.position = links[1].transform.position;
        Trail(wake, groundPoint, phase == Phase.Tunnel || phase == Phase.Warning || phase == Phase.Chase);
        Trail(excavation, soil, digging || phase == Phase.Rise || phase == Phase.Bend ||
            phase == Phase.Windup || phase == Phase.Fire || phase == Phase.Fall);
    }

    private AudioSource CreateSoilSource(string label)
    {
        var source = new GameObject(label).AddComponent<AudioSource>();
        source.transform.SetParent(transform, false);
        source.playOnAwake = false;
        source.clip = burrowLoop;
        source.loop = true;
        source.volume = 0;
        source.spatialBlend = 1;
        source.dopplerLevel = 0;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = Mathf.Min(12, burrowRange * .5f);
        source.maxDistance = burrowRange;
        source.gameObject.AddComponent<MoonMortarPauseAudio>().Bind(source);
        return source;
    }

    private void UpdateBurrowing(float dt, Vector3 groundPoint, Vector3 soil, bool digging)
    {
        if (!cutterSoil) return;
        // The rising body churns the breach even after the cutter clears it.
        // Leave the stationary warning and above-ground weapons room in the mix.
        float gain = phase == Phase.Tunnel || phase == Phase.Rise ? 1 :
            phase == Phase.Chase ? surfaceChaseVolume : 0;
        float pitch = phase == Phase.Tunnel ? .86f : phase == Phase.Rise ? 1.09f : .97f;
        MixSoil(cutterSoil, phase == Phase.Rise ? site : groundPoint, gain, pitch, dt);

        // The last rings can still be entering the soil far behind the cutter.
        float tailGain = phase == Phase.Dive ? 1 : trailingSoilVolume;
        MixSoil(tailSoil, soil, digging ? tailGain : 0, .92f, dt);
        if (motor)
            motor.volume = motorVolume * (1 - motorDucking * Mathf.Max(cutterSoil.volume, tailSoil.volume));
    }

    private void MixSoil(AudioSource source, Vector3 point, float gain, float pitch, float dt)
    {
        float target = gain * burrowVolume * volume;
        if (target > 0)
        {
            source.transform.position = point;
            source.pitch = pitch * burrowPitch * Pace;
            // A paused source reports isPlaying=false until its pause handler runs.
            if (source.volume <= 0)
            {
                // Offset each pass without consuming gameplay randomness.
                source.time = Mathf.Repeat(age + (source == tailSoil ? 2.7f : 0), source.clip.length);
                source.Play();
            }
        }
        else if (source.volume <= 0) return;

        float fade = target > source.volume ? burrowFadeIn : burrowFadeOut;
        source.volume = Mathf.MoveTowards(source.volume, target, dt / fade);
        if (source.volume <= 0) source.Stop();
    }

    private static void Trail(ParticleSystem fx, Vector3 p, bool on)
    {
        if (!fx) return;
        fx.transform.position = p;
        if (on && !fx.isEmitting) fx.Play();
        if (!on && fx.isEmitting) fx.Stop();
    }

    internal void ShareDamage(float lost, Vector3 contact)
    {
        if (defeated || aborted || !Head) return;
        transferring = true;
        float damage = lost * damageTransfer;
        if (damage >= Head.CurrentHealth && !Head.enabled)
        {
            // The core can be travelling right underneath the player when a
            // trailing section takes the last hit. Drop loot at the visible kill.
            Vector3 drop = Ground(contact);
            if (Flat(drop - Target).sqrMagnitude < 64 &&
                FindSite(Target, Direction(drop - Target, heading), 11, out Vector3 safe)) drop = safe;
            Head.transform.position = drop + Vector3.up;
        }
        Head.TransferDamage(damage);
        transferring = false;
    }

    internal void HeadHit(float lost)
    {
        if (transferring || arrival || phase != Phase.Windup && phase != Phase.Fire ||
            attack != Attack.ExcavationBeam) return;
        headDamage += lost;
        if (headDamage < Head.MaxHealth * interruptFraction) return;
        Burst(explosionFX, spine.Tip, 2);
        Shake(spine.Tip, breakShake);
        StopAttack();
        Play(breakSound, spine.Tip);
        Set(Phase.Recover, interruptStun);
    }

    internal override void DamageTarget(float amount)
    {
        var car = Occupied;
        float thorns = car ? car.VehicleThornsDamage : player.thornsDamage;
        if (player.TakeDamage(amount * damageScale) && thorns > 0 && !aborted && !defeated && Head)
            Head.TransferDamage(thorns);
    }

    internal void Killed(DestructibleEnemyStructure source)
    {
        if (defeated || aborted) return;
        defeated = true;
        horde.MarkBossLethal(this);
        StopAll();
        nextExplosion = links.Length - 1;
        clock = 0;
    }

    private void TickDeath(float dt)
    {
        clock -= dt;
        if (clock > 0) return;
        if (nextExplosion < 0) { finished = true; return; }
        var link = links[nextExplosion];
        Vector3 position = link.transform.position;
        if (position.y < Ground(position).y) position = Ground(position);
        bool final = nextExplosion-- == 0;
        Burst(explosionFX, position, final ? 5 : 1.6f);
        if (final) Shake(position, finaleShake);
        if (final || nextExplosion % 3 == 0) Play(final ? finaleSound : breakSound, position, final ? 1 : .45f);
        link.gameObject.SetActive(false);
        clock = final ? .8f : chainInterval;
    }

    private void StopAll()
    {
        StopAttack();
        wave?.Dispose();
        wave = null;
        rounds?.Dispose();
        if (motor) motor.Stop();
        if (cutterSoil) cutterSoil.Stop();
        if (tailSoil) tailSoil.Stop();
        if (wake) wake.Stop();
        if (excavation) excavation.Stop();
        if (overloadSmoke) overloadSmoke.Stop();
        if (links != null) foreach (var link in links) if (link) link.Disarm();
    }
    public override void Abort()
    {
        if (aborted) return;
        aborted = true;
        StopAll();
        if (scorches) scorches.ReleaseSource();
    }
    private void OnDisable() => Abort();
    internal void PlayBreak(Vector3 p)
    {
        Play(breakSound, p, .72f);
        Shake(p, breakShake);
    }
    private void Play(AudioClip clip, Vector3 point, float gain = 1)
    {
        if (clip && volume > 0) AudioManager.Play3D(clip, point, gain * volume, Random.Range(.91f, 1.04f), 8, 205);
    }
    private static void Burst(GameObject prefab, Vector3 p, float scale) =>
        LocoBoss.Spawn(prefab, p, Quaternion.identity, scale, 6);
    internal override void GroundStrike(Vector3 point, Vector3 normal) => Burst(impactFX, point, .25f);
}
