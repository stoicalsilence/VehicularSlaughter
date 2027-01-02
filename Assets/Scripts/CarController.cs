/*
MESSAGE FROM CREATOR: This script was coded by Mena. You can use it in your games either these are commercial or
personal projects. You can even add or remove functions as you wish. However, you cannot sell copies of this
script by itself, since it is originally distributed as a free product.
I wish you the best for your project. Good luck!

P.S: If you need more cars, you can check my other vehicle assets on the Unity Asset Store, perhaps you could find
something useful for your game. Best regards, Mena.
*/

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class CarController : MonoBehaviour
{
    private VehicleRunOverFeedback runOverFeedback;
    private MotorcycleBalance motorcycle;

    [Header("Stats")]
    [SerializeField] private CarStats carStats;

    //CAR SETUP
    public int maxSpeed => carStats.maxSpeed; //The maximum speed that the car can reach in km/h.

    public int maxReverseSpeed => carStats.maxReverseSpeed; //The maximum speed that the car can reach while going on reverse in km/h.

    public int accelerationMultiplier => carStats.accelerationMultiplier; // How fast the car can accelerate. 1 is a slow acceleration and 10 is the fastest.

    public int maxSteeringAngle => carStats.maxSteeringAngle; // The maximum angle that the tires can reach while rotating the steering wheel.

    public float steeringSpeed => carStats.steeringSpeed; // How fast the steering wheel turns.

    public int brakeForce => carStats.brakeForce; // The strength of the wheel brakes.

    public int decelerationMultiplier => carStats.decelerationMultiplier; // How fast the car decelerates when the user is not using the throttle.

    public int handbrakeDriftMultiplier => carStats.handbrakeDriftMultiplier; // How much grip the car loses when the user hit the handbrake.
    [Space(10)]
    public Vector3 bodyMassCenter; // This is a vector that contains the center of mass of the car. I recommend to set this value
                                   // in the points x = 0 and z = 0 of your car. You can select the value that you want in the y axis,
                                   // however, you must notice that the higher this value is, the more unstable the car becomes.
                                   // Usually the y value goes from 0 to 1.5.

    //WHEELS

    //[Header("WHEELS")]

    /*
    The following variables are used to store the wheels' data of the car. We need both the mesh-only game objects and wheel
    collider components of the wheels. The wheel collider components and 3D meshes of the wheels cannot come from the same
    game object; they must be separate game objects.
    */
    public GameObject frontLeftMesh;
    public WheelCollider frontLeftCollider;
    [Space(10)]
    public GameObject frontRightMesh;
    public WheelCollider frontRightCollider;
    [Space(10)]
    public GameObject rearLeftMesh;
    public WheelCollider rearLeftCollider;
    [Space(10)]
    public GameObject rearRightMesh;
    public WheelCollider rearRightCollider;

    //PARTICLE SYSTEMS

    [Space(20)]
    //[Header("EFFECTS")]
    [Space(10)]
    //The following variable lets you to set up particle systems in your car
    public bool useEffects = false;

    // The following particle systems are used as tire smoke when the car drifts.
    public ParticleSystem RLWParticleSystem;
    public ParticleSystem RRWParticleSystem;

    [Space(10)]
    // The following trail renderers are used as tire skids when the car loses traction.
    public TrailRenderer RLWTireSkid;
    public TrailRenderer RRWTireSkid;

    private TrailRenderer rearLeftSkidSegment;
    private TrailRenderer rearRightSkidSegment;
    private TireTrails tireTrails;

    [Space(10)]
    [Tooltip("Exhaust particles. Emission runs only while forward throttle is being applied. Use a looping particle system for continuous exhaust.")]
    public ParticleSystem exhaustParticles;

    [Tooltip("Assign dedicated brake-light meshes/lights here. They are enabled only while the car is actively braking; do not assign tail lamps that should stay visible all the time.")]
    public GameObject[] rearBrakeLights;

    [Header("Optional fire trail item")]
    [SerializeField] private CarFireTrail fireTrail;

    //SPEED TEXT (UI)

    [Space(20)]
    //[Header("UI")]
    [Space(10)]
    // Optional standalone TMP output. Leave disabled when using SpeedometerMeter.
    public bool useUI = false;
    public TextMeshProUGUI carSpeedText;
    public GameObject parkBrakeIcon;

    //SOUNDS

    [Space(20)]
    //[Header("Sounds")]
    [Space(10)]
    //The following variable lets you to set up sounds for your car such as the car engine or tire screech sounds.
    public bool useSounds = false;
    public AudioSource carEngineSound; // This variable stores the sound of the car engine.
    public AudioSource tireScreechSound; // This variable stores the sound of the tire screech (when the car is drifting).
    private bool enginePaused;
    float initialCarEngineSoundPitch; // Used to store the initial pitch of the car engine sound.

    [Min(0.1f)]
    [Tooltip("How quickly the engine pitch rises when throttle is applied.")]
    public float enginePitchRiseSpeed = 10f;

    [Min(0.1f)]
    [Tooltip("How quickly the engine pitch returns to its normal pitch after throttle is released.")]
    public float enginePitchReturnSpeed = 3f;

    [Range(0f, 1f)]
    [Tooltip("Fraction of the normal speed-based pitch increase while the car rolls without a driver.")]
    public float unoccupiedCoastPitch = .55f;

    [Min(0f)]
    [Tooltip("Seconds of gameplay before the engine loop starts.")]
    public float engineStartupDelay = .5f;

    // CRASH EFFECTS
    [Space(20)]
    [Header("CRASH EFFECTS")]
    public bool useCrashEffects = true;

    [Tooltip("Collisions below this impact speed will not trigger crash effects. Speeds are in km/h.")]
    [Min(0f)]
    public float minimumCrashSpeedKmh = 8f;

    [Tooltip("Impacts at or above this speed use the medium crash effects.")]
    [Min(0f)]
    public float mediumCrashSpeedKmh = 25f;

    [Tooltip("Impacts at or above this speed use the heavy crash effects.")]
    [Min(0f)]
    public float heavyCrashSpeedKmh = 50f;

    [Tooltip("Minimum time between crash effects, in seconds.")]
    [Min(0f)]
    public float crashCooldown = 0.25f;

    [Tooltip("Only collisions with objects on these layers can trigger crash effects. Set this to Everything to allow all layers.")]
    public LayerMask crashLayerMask = ~0;

    [Space(10)]
    [Tooltip("Non-looping particle prefab for light impacts. It is spawned at the collision point.")]
    public ParticleSystem lightCrashParticlesPrefab;
    public AudioClip lightCrashSound;

    [Space(5)]
    [Tooltip("Non-looping particle prefab for medium impacts. It is spawned at the collision point.")]
    public ParticleSystem mediumCrashParticlesPrefab;
    public AudioClip mediumCrashSound;

    [Space(5)]
    [Tooltip("Non-looping particle prefab for heavy impacts. It is spawned at the collision point.")]
    public ParticleSystem heavyCrashParticlesPrefab;
    public AudioClip heavyCrashSound;

    [Range(0f, 1f)]
    [Tooltip("Volume multiplier for crash sounds played at the collision point.")]
    public float crashSoundVolume = 1f;

    float nextCrashEffectTime;

    // VEHICLE DURABILITY AND HORDE IMPACTS
    [Space(20)]
    [Header("VEHICLE DURABILITY / ENEMY IMPACTS")]
    [SerializeField] private bool enableVehicleImpactSystem = true;
    [Tooltip("Minimum downward speed in m/s for a landing. Total speed must still reach this car's ram threshold.")]
    [SerializeField, Min(0f)] private float minimumLandingSpeed = 3f;
    [SerializeField] private LayerMask landingEnemyLayers = 1 << 7;

    public ParticleSystem severeDamageParticleEffect;
    public AudioClip[] severeDamageSounds;
    public bool severeDamageActive;

    private float maxVehicleHealth => carStats.maxVehicleHealth;

    // Read-only HUD access to the authoritative stats and initialization state.
    public float MaxVehicleHealth => carStats != null ? maxVehicleHealth : 0f;
    public bool IsVehicleHealthInitialized => vehicleHealthInitialized;
    internal bool CanRepairVehicle => enableVehicleImpactSystem && vehicleHealthInitialized &&
                                      !vehicleWrecked && currentVehicleHealth > 0f;

    private float minimumRunOverSpeedKmh => carStats.minimumRunOverSpeedKmh;

    private float maximumImpactSpeedKmh => carStats.maximumImpactSpeedKmh;

    private float minimumEnemyDamage => carStats.minimumEnemyDamage;

    private float maximumEnemyDamage => carStats.maximumEnemyDamage;

    private float minimumVehicleDamagePerHit => carStats.minimumVehicleDamagePerHit;

    private float maximumVehicleDamagePerHit => carStats.maximumVehicleDamagePerHit;

    public float currentVehicleHealth;
    public bool vehicleWrecked;
    private float tarotProtectionUntil;
    private bool applyingDeathTarot;
    public bool HasTarotProtection => Time.time < tarotProtectionUntil;
    public bool CanReceiveDeathTarot => enableVehicleImpactSystem && vehicleHealthInitialized && !vehicleWrecked && currentVehicleHealth > 0f;

    public void ApplyDeathTarot(float graceSeconds)
    {
        if (!CanReceiveDeathTarot || carStats == null) return;
        tarotProtectionUntil = Mathf.Max(tarotProtectionUntil, Time.time + Mathf.Max(0f, graceSeconds));
        float oldMaximum = MaxVehicleHealth;
        float newMaximum = Mathf.Max(1f, oldMaximum * 0.5f);
        if (Mathf.Approximately(oldMaximum, newMaximum)) return;
        float newCurrent = Mathf.Clamp(currentVehicleHealth * (newMaximum / oldMaximum), 1f, newMaximum);
        applyingDeathTarot = true;
        try { carStats.MaxVehicleHealth = newMaximum; }
        finally { applyingDeathTarot = false; }
        currentVehicleHealth = newCurrent;
        VehicleHealthChanged?.Invoke(currentVehicleHealth, maxVehicleHealth);
        PlayDamageFeedback();
    }
    public void ClearTarotProtection() { tarotProtectionUntil = 0f; }

    [Header("Vehicle Destruction")]
    [SerializeField] private PlayerRadio playerRadio;
    public PlayerRadio AssignedRadio => playerRadio;
    [Tooltip("Optional override. If empty, reuse the radio's airstrike explosion prefab.")]
    [SerializeField] private GameObject carExplosionPrefab;
    [Tooltip("Optional blast centre. Defaults to the car's centre of mass.")]
    [SerializeField] private Transform carExplosionPoint;
    [SerializeField, Min(0.01f)] private float carExplosionBaseVisualRadius = 5f;
    [SerializeField, Min(0f)] private float carExplosionKnockback = 8f;
    [SerializeField, Min(0.1f)] private float carExplosionLifetime = 3f;
    [SerializeField] private ParticleSystem wreckFire;
    [SerializeField] private TurretGun vehicleTurret;
    [SerializeField] private XPBlobCollector vehicleXPCollector;
    [SerializeField, Min(0f)] private float ejectionHorizontalSpeed = 12f;
    [SerializeField, Min(0f)] private float ejectionVerticalSpeed = 10f;

    [Header("EMP / Battery")]
    [SerializeField, Min(0.1f)] private float empDisableDuration = 15f;
    [Tooltip("Dedicated looping blue electrical sparks on the car; not the wreck fire.")]
    [SerializeField] private ParticleSystem empDisabledParticles;
    [Tooltip("Optional HUD text: battery health or countdown. Leave unassigned if unused.")]
    [SerializeField] private TextMeshProUGUI batteryStatusText;
    private const int MaxBatteryHP = 2;
    private int batteryHP = MaxBatteryHP;
    private float empDisabledUntil;
    public int BatteryHP => batteryHP;
    public int MaxBatteryHealth => MaxBatteryHP;
    public bool IsEmpDisabled => empDisabledUntil > 0f;
    public float EmpSecondsRemaining => IsEmpDisabled ? Mathf.Max(0f, empDisabledUntil - Time.time) : 0f;
    public float EmpRecoveryProgress => 1f - Mathf.Clamp01(EmpSecondsRemaining / Mathf.Max(.1f, empDisableDuration));
    public event Action<int, int> BatteryHealthChanged;
    private int lastBatteryDisplayHP = -1;
    private int lastBatteryDisplaySeconds = -1;
    private bool lastBatteryDisplayWrecked;

    private bool turretWasEnabled;
    private bool collectorWasEnabled;

    // Legacy scene reference only; no damage-number updates are performed.
    [HideInInspector] public TextMeshProUGUI lastDamageTakenText;
    private float enemyContactDamageCooldown => carStats.enemyContactDamageCooldown;

    private float vehicleThornsDamage => carStats.vehicleThornsDamage;
    public float VehicleThornsDamage => vehicleThornsDamage;

    public AudioClip damageSound;
    public ParticleSystem damageParticles;
    [SerializeField] private CarDamageHitVfx damageHitVfx;

    // Contact damage is tracked independently for each enemy. This prevents one
    // enemy's cooldown from suppressing damage from the rest of the horde.
    private sealed class EnemyContactState
    {
        public float nextDamageTime;
        public float lastContactTime;
    }

    private bool vehicleHealthInitialized;

    private readonly Dictionary<HordeEnemy, EnemyContactState> enemyContactStates =
        new Dictionary<HordeEnemy, EnemyContactState>();

    // Reused buffer so stale contact entries can be removed without allocating
    // a new list every physics frame.
    private readonly List<HordeEnemy> staleEnemyContacts =
        new List<HordeEnemy>();

    // Forget enemies that have not generated a collision callback recently.
    // This also handles pooled/despawned enemies and avoids stale dictionary entries.
    private const float EnemyContactForgetDelay = 0.25f;

    public bool IsVehicleWrecked => vehicleWrecked;
    public TurretGun VehicleTurret => vehicleTurret;

    // Subscribe from a HUD or game manager if you want to display vehicle health.
    public event Action<float, float> VehicleHealthChanged;
    public event Action<float> VehicleHealthRestored;
    // A reset is not ordinary healing; HUDs can snap instead of animating.
    public event Action VehicleHealthReset;

    //CAR DATA

    [HideInInspector]
    public float carSpeed; // Legacy drivetrain value: keep existing torque/FX behavior.

    /// <summary>Horizontal chassis speed in km/h, independent of wheel slip.</summary>
    public float ActualSpeedKmh
    {
        get
        {
            if (carRigidbody == null) return 0f;
            Vector3 velocity = carRigidbody.velocity;
            velocity.y = 0f;
            return velocity.magnitude * 3.6f;
        }
    }

    /// <summary>Signed horizontal speed along the vehicle heading, in km/h.</summary>
    public float SignedForwardSpeedKmh
    {
        get
        {
            if (carRigidbody == null) return 0f;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) return 0f;
            return Vector3.Dot(carRigidbody.velocity, forward.normalized) * 3.6f;
        }
    }

    public float SpeedometerMaximumKmh => carStats != null
        ? Mathf.Max(1f, carStats.maxSpeed) : 1f;
    [HideInInspector]
    public bool isDrifting; // Used to know whether the car is drifting or not.
    [HideInInspector]
    public bool isTractionLocked; // Used to know whether the traction of the car is locked or not.

    //PRIVATE VARIABLES

    /*
    IMPORTANT: The following variables should not be modified manually since their values are automatically given via script.
    */
    Rigidbody carRigidbody; // Stores the car's rigidbody.
    Vector3 velocityBeforePhysicsStep;
    float steeringAxis; // Used to know whether the steering wheel has reached the maximum value. It goes from -1 to 1.
    float throttleAxis; // Used to know whether the throttle has reached the maximum value. It goes from -1 to 1.
    float driftingAxis;
    float localVelocityZ;
    float localVelocityX;
    bool deceleratingCar;

    // The vehicle can remain active physically while player input is disabled (for example,
    // when the player exits it). VehicleSeat owns this switch.
    [SerializeField, Tooltip("When false, keyboard driving input is ignored. Vehicle physics and effects continue.")]
    private bool playerDrivingEnabled = true;

    [Header("Parking Brake")]
    [SerializeField] private KeyCode parkingBrakeKey = KeyCode.V;
    [SerializeField, Min(1000f)] private float parkingBrakeTorque = 15000f;
    [SerializeField, Min(0f), Tooltip("Extra grounded braking in metres per second squared.")]
    private float parkingBrakeDeceleration = 14f;
    [SerializeField, Min(0f)] private float autoParkBelowKmh = 10f;
    [SerializeField, Min(0.01f)] private float parkingLockSpeed = 0.3f;
    [SerializeField, Tooltip("Played when the parking brake is engaged or released.")]
    private AudioClip parkingBrakeToggleSound;
    [SerializeField, Min(0f)]
    private float parkingBrakeToggleCooldown = 1f;

    private float nextParkingBrakeToggleTime;

    private bool parkingBrakeEngaged;
    private bool parkingPositionLocked;
    private RigidbodyConstraints constraintsBeforeParking;
    public bool IsParkingBrakeEngaged => parkingBrakeEngaged;

    // Only an occupant of this specific car may engage or release its parking brake.
    private bool HasPlayerInDriverSeat()
    {
        foreach (PlayerVehicleInteractor occupant in GetComponentsInChildren<PlayerVehicleInteractor>(true))
        {
            if (occupant.IsInVehicle && occupant.currentCarController == this)
                return true;
        }
        return false;
    }

    public void SetParkingBrake(bool engaged)
    {
        if (Time.time < nextParkingBrakeToggleTime) return;
        ChangeParkingBrake(engaged, false);
    }

    internal void ParkOnDriverExit()
    {
        if (ActualSpeedKmh < autoParkBelowKmh)
            ChangeParkingBrake(true, true);
    }

    private void ChangeParkingBrake(bool engaged, bool automatic)
    {
        if (!HasPlayerInDriverSeat() || parkingBrakeEngaged == engaged || vehicleWrecked) return;
        parkingBrakeEngaged = engaged;
        nextParkingBrakeToggleTime = automatic ? Time.time : Time.time + parkingBrakeToggleCooldown;
        if (parkingBrakeToggleSound != null)
            AudioManager.Play2D(parkingBrakeToggleSound, 1f);

        if (engaged)
        {
            if (!automatic) FirstRunHints.Complete(FirstRunHints.Tip.Park);
            CancelInvoke(nameof(DecelerateCar));
            deceleratingCar = false;
            throttleAxis = 0f;
            // Keep the normal drifting handbrake independent of parking.
            ApplyParkingBrake();
        }
        else
        {
            UnlockParkingPosition();
            if (!IsEmpDisabled) ReleaseBrakes();
        }
    }

    // RunStartSpawn calls this once, before driving input or the first physics step.
    internal void ParkForRunStart()
    {
        parkingBrakeEngaged = true;
        ApplyParkingBrake();
    }

    private void UnlockParkingPosition()
    {
        if (!parkingPositionLocked || carRigidbody == null) return;
        carRigidbody.constraints = constraintsBeforeParking;
        parkingPositionLocked = false;
        carRigidbody.WakeUp();
    }

    private void ApplyParkingBrake()
    {
        if (!parkingBrakeEngaged) return;
        // A parking brake is not a drifting handbrake: lock wheel rotation without removing grip.
        frontLeftCollider.motorTorque = frontRightCollider.motorTorque = 0f;
        rearLeftCollider.motorTorque = rearRightCollider.motorTorque = 0f;
        frontLeftCollider.brakeTorque = frontRightCollider.brakeTorque = parkingBrakeTorque;
        rearLeftCollider.brakeTorque = rearRightCollider.brakeTorque = parkingBrakeTorque;
    }

    private void FixedUpdateParkingBrake()
    {
        if (!parkingBrakeEngaged || carRigidbody == null || vehicleWrecked) return;
        ApplyParkingBrake();
        // Let the bike settle before locking a parked chassis in place.
        if (motorcycle != null && (transform.up.y < .5f || Mathf.Abs(transform.right.y) > .12f))
        {
            UnlockParkingPosition();
            return;
        }
        if (parkingPositionLocked || carRigidbody.isKinematic) return;

        // Never suspend a car in mid-air: at least two wheels must touch the ground.
        WheelHit hit;
        int grounded = 0;
        if (frontLeftCollider.GetGroundHit(out hit)) grounded++;
        if (frontRightCollider.GetGroundHit(out hit)) grounded++;
        if (rearLeftCollider.GetGroundHit(out hit)) grounded++;
        if (rearRightCollider.GetGroundHit(out hit)) grounded++;
        if (grounded < 2) return;

        Vector3 velocity = carRigidbody.velocity;
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
        horizontal = Vector3.MoveTowards(horizontal, Vector3.zero, parkingBrakeDeceleration * Time.fixedDeltaTime);
        carRigidbody.velocity = new Vector3(horizontal.x, velocity.y, horizontal.z);
        if (carRigidbody.velocity.sqrMagnitude > parkingLockSpeed * parkingLockSpeed) return;

        constraintsBeforeParking = carRigidbody.constraints;
        parkingPositionLocked = true;
        carRigidbody.velocity = Vector3.zero;
        carRigidbody.angularVelocity = Vector3.zero;
        carRigidbody.constraints = RigidbodyConstraints.FreezeAll;
    }

    public bool PlayerDrivingEnabled => playerDrivingEnabled && !vehicleWrecked && !IsEmpDisabled;
    public void SetPlayerDrivingEnabled(bool value)
    {
        playerDrivingEnabled = value && !vehicleWrecked;
    }
    /*
    The following variables are used to store information about sideways friction of the wheels (such as
    extremumSlip,extremumValue, asymptoteSlip, asymptoteValue and stiffness). We change this values to
    make the car to start drifting.
    */
    WheelFrictionCurve FLwheelFriction;
    float FLWextremumSlip;
    WheelFrictionCurve FRwheelFriction;
    float FRWextremumSlip;
    WheelFrictionCurve RLwheelFriction;
    float RLWextremumSlip;
    WheelFrictionCurve RRwheelFriction;
    float RRWextremumSlip;


    private void Awake()
    {
        motorcycle = GetComponent<MotorcycleBalance>();
        GameInput.RegisterLegacyDefault(GameAction.ParkingBrake, parkingBrakeKey);
        if (carStats == null)
            carStats = GetComponent<CarStats>();

        if (carStats == null)
        {
            Debug.LogError(
                "CarController requires a CarStats component on the same GameObject.",
                this
            );

            enabled = false;
            return;
        }
        if (fireTrail == null)
            fireTrail = GetComponent<CarFireTrail>();

        if (damageHitVfx == null)
            damageHitVfx = GetComponent<CarDamageHitVfx>();
        if (damageHitVfx == null)
            damageHitVfx = gameObject.AddComponent<CarDamageHitVfx>();

        // Cache these before the player is parented to the vehicle.
        if (vehicleTurret == null)
            vehicleTurret = GetComponentInChildren<TurretGun>(true);

        if (vehicleXPCollector == null)
        {
            foreach (XPBlobCollector collector in GetComponentsInChildren<XPBlobCollector>(true))
            {
                if (collector.GetComponentInParent<PlayerVehicleInteractor>() != null)
                    continue;

                vehicleXPCollector = collector;
                break;
            }
        }
    }

    // Cache the tuned curve so releasing the handbrake restores this car's grip.
    private WheelFrictionCurve ConfigureGrip(WheelCollider wheel, out float originalSlip)
    {
        WheelFrictionCurve forward = wheel.forwardFriction;
        WheelFrictionCurve sideways = wheel.sidewaysFriction;
        forward.stiffness *= carStats.groundGrip;
        sideways.stiffness *= carStats.groundGrip;
        wheel.forwardFriction = forward;
        wheel.sidewaysFriction = sideways;
        originalSlip = sideways.extremumSlip;
        return sideways;
    }

    void Start()
    {
        //In this part, we set the 'carRigidbody' value with the Rigidbody attached to this
        //gameObject. Also, we define the center of mass of the car with the Vector3 given
        //in the inspector.
        carRigidbody = gameObject.GetComponent<Rigidbody>();
        carRigidbody.centerOfMass = bodyMassCenter;
        if (useEffects)
        {
            var prefab = Resources.Load<TireTrails>("Tire Trails");
            if (prefab != null) tireTrails = Instantiate(prefab);
        }

        currentVehicleHealth = maxVehicleHealth;
        vehicleWrecked = false;
        vehicleHealthInitialized = true;
        if (wreckFire != null)
            wreckFire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        VehicleHealthChanged?.Invoke(currentVehicleHealth, maxVehicleHealth);

        FLwheelFriction = ConfigureGrip(frontLeftCollider, out FLWextremumSlip);
        FRwheelFriction = ConfigureGrip(frontRightCollider, out FRWextremumSlip);
        RLwheelFriction = ConfigureGrip(rearLeftCollider, out RLWextremumSlip);
        RRwheelFriction = ConfigureGrip(rearRightCollider, out RRWextremumSlip);

        // We save the initial pitch of the car engine sound.
        if (carEngineSound != null)
        {
            initialCarEngineSoundPitch = carEngineSound.pitch;
            carEngineSound.loop = true;
            carEngineSound.Stop();
        }

        // A car placed by RunStartSpawn already has its parking brake engaged.
        if (exhaustParticles != null)
        {
            exhaustParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        SetBrakeLights(parkingBrakeEngaged);

        // Optional standalone TMP display; the procedural HUD owns its own text.
        if (useUI && carSpeedText != null)
        {
            CarSpeedUI();
            InvokeRepeating(nameof(CarSpeedUI), 0.1f, 0.1f);
        }

        if (useSounds)
        {
            InvokeRepeating(nameof(CarSounds), 0f, 0.1f);
        }
        else if (!useSounds)
        {
            if (tireScreechSound != null)
            {
                tireScreechSound.Stop();
            }
        }

        if (!useEffects)
        {
            if (RLWParticleSystem != null)
            {
                RLWParticleSystem.Stop();
            }
            if (RRWParticleSystem != null)
            {
                RRWParticleSystem.Stop();
            }
        }

        if (RLWTireSkid != null)
            RLWTireSkid.enabled = false;
        if (RRWTireSkid != null)
            RRWTireSkid.enabled = false;

        // Hide the old indicator once, if a legacy scene still assigns it.
        if (lastDamageTakenText != null)
        {
            lastDamageTakenText.text = string.Empty;
            lastDamageTakenText.enabled = false;
        }
        ResetBattery();
    }

    // Handle enemy gameplay impacts separately from optional crash VFX/audio.
    void OnCollisionEnter(Collision collision)
    {
        if (collision == null)
            return;

        if (HandleVehicleContact(collision)) return;

        // Crash effects are cosmetic and must not control whether gameplay damage runs.
        if (!useCrashEffects)
            return;

        // Ignore layers that are not included in the crash mask.
        if ((crashLayerMask.value & (1 << collision.gameObject.layer)) == 0)
        {
            return;
        }

        if (Time.time < nextCrashEffectTime)
        {
            return;
        }

        // Unity reports relative velocity in metres per second; inspector thresholds use km/h.
        float impactSpeedKmh = collision.relativeVelocity.magnitude * 3.6f;
        // On the sand and ramps a fast graze is common. Only the speed into
        // the driving surface should trigger crash effects.
        if (RunLoadout.Desert != null && collision.contactCount > 0)
        {
            Vector3 normal = collision.GetContact(0).normal;
            if (normal.y > .65f)
                impactSpeedKmh = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal)) * 3.6f;
        }
        float minimumThreshold = Mathf.Max(0f, minimumCrashSpeedKmh);
        float mediumThreshold = Mathf.Max(minimumThreshold, mediumCrashSpeedKmh);
        float heavyThreshold = Mathf.Max(mediumThreshold, heavyCrashSpeedKmh);

        if (impactSpeedKmh < minimumThreshold)
        {
            return;
        }

        Vector3 impactPoint = transform.position;
        Vector3 impactNormal = -transform.forward;
        if (collision.contactCount > 0)
        {
            ContactPoint contact = collision.GetContact(0);
            impactPoint = contact.point;
            impactNormal = contact.normal;
        }

        ParticleSystem particlesToPlay;
        AudioClip soundToPlay;

        if (impactSpeedKmh >= heavyThreshold)
        {
            particlesToPlay = heavyCrashParticlesPrefab;
            soundToPlay = heavyCrashSound;
        }
        else if (impactSpeedKmh >= mediumThreshold)
        {
            particlesToPlay = mediumCrashParticlesPrefab;
            soundToPlay = mediumCrashSound;
        }
        else
        {
            particlesToPlay = lightCrashParticlesPrefab;
            soundToPlay = lightCrashSound;
        }

        PlayCrashEffects(particlesToPlay, soundToPlay, impactPoint, impactNormal);
        nextCrashEffectTime = Time.time + Mathf.Max(0f, crashCooldown);
    }

    // Also evaluate ongoing contact. This catches the case where the car first
    // touches an enemy below the run-over threshold, then accelerates while still
    // in contact. The enemy's vehicleHitCooldown prevents per-frame damage.
    void OnCollisionStay(Collision collision)
    {
        if (collision == null)
            return;

        HandleVehicleContact(collision);
    }

    // Only EMP detonation consumes the collision and suppresses crash effects.
    private bool HandleVehicleContact(Collision collision)
    {
        HordeEnemy enemy = collision.collider != null
            ? collision.collider.GetComponentInParent<HordeEnemy>() : null;
        if (enemy != null && HandleSpecialContact(enemy, collision.contactCount > 0
                ? collision.GetContact(0).point : enemy.transform.position)) return true;

        HandleEnemyImpact(collision, enemy);
        return false;
    }

    private bool HandleSpecialContact(HordeEnemy enemy, Vector3 point)
    {
        if (enemy.IsEMP)
        {
            if (!HasTarotProtection) enemy.DetonateEMP(this, point);
            return true;
        }
        if (!enemy.IsDead && enemy.ChunkyImpact) enemy.ChunkyImpact.TryLaunchVehicle(this);
        return false;
    }


    // Suspension forces from a heavy car can launch a light bot through the terrain.
    // Keep solid chassis collisions, but never let the suspension use a bot as ground.
    internal void IgnoreWheelSupport(Collider enemy)
    {
        Physics.IgnoreCollision(frontLeftCollider, enemy);
        Physics.IgnoreCollision(frontRightCollider, enemy);
        Physics.IgnoreCollision(rearLeftCollider, enemy);
        Physics.IgnoreCollision(rearRightCollider, enemy);
    }

    private const float MinLandingNormalY = .45f;
    private float landingSpeedKmh;

    private void CheckWheelLanding(WheelCollider wheel)
    {
        if (vehicleWrecked || !wheel.enabled) return;

        // Start above the axle so a fast drop cannot skip the suspension travel
        // and begin the sphere cast already overlapping the enemy.
        Transform axle = wheel.transform;
        float scale = Mathf.Abs(axle.lossyScale.y);
        float radius = wheel.radius * scale;
        float lift = Mathf.Max(radius, -velocityBeforePhysicsStep.y * Time.fixedDeltaTime);
        Vector3 start = axle.TransformPoint(wheel.center) + axle.up * lift;
        if (!Physics.SphereCast(start, radius, -axle.up, out RaycastHit hit,
                lift + wheel.suspensionDistance * scale, landingEnemyLayers,
                QueryTriggerInteraction.Ignore) || hit.normal.y < MinLandingNormalY) return;

        var enemy = hit.collider.GetComponentInParent<HordeEnemy>();
        if (!enemy || enemy.IsDead || HandleSpecialContact(enemy, hit.point)) return;
        RamEnemy(enemy, hit.point, landingSpeedKmh, true);
    }

    /// <summary>One battery point per EMP. No hull damage and no stacked shutdowns.</summary>
    public bool TakeEMPBatteryHit()
    {
        if (HasTarotProtection || !vehicleHealthInitialized || vehicleWrecked || currentVehicleHealth <= 0f || IsEmpDisabled) return false;
        batteryHP = Mathf.Max(0, batteryHP - 1);
        if (batteryHP == 0)
        {
            empDisabledUntil = Time.time + Mathf.Max(0.1f, empDisableDuration);
            // Preserve seat occupancy and playerDrivingEnabled. Reuse the existing
            // wheel/audio shutdown without invoking wreck, explosion or ejection.
            StopWreckDriving();
            if (vehicleTurret != null) vehicleTurret.SetEmpDisabled(true);
            if (empDisabledParticles != null) empDisabledParticles.Play(true);
        }
        BatteryHealthChanged?.Invoke(batteryHP, MaxBatteryHP);
        RefreshBatteryHUD();
        return true;
    }

    private void ClearEMPShutdown()
    {
        bool wasDisabled = IsEmpDisabled;
        empDisabledUntil = 0f;
        if (vehicleTurret != null) vehicleTurret.SetEmpDisabled(false);
        if (empDisabledParticles != null)
            empDisabledParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (wasDisabled && !vehicleWrecked) ReleaseBrakes();
    }

    private void ResetBattery()
    {
        ClearEMPShutdown();
        batteryHP = MaxBatteryHP;
        BatteryHealthChanged?.Invoke(batteryHP, MaxBatteryHP);
        RefreshBatteryHUD();
    }

    private void RefreshBatteryHUD()
    {
        if (batteryStatusText == null) return;
        int seconds = Mathf.CeilToInt(EmpSecondsRemaining);
        if (lastBatteryDisplayHP == batteryHP && lastBatteryDisplaySeconds == seconds &&
            lastBatteryDisplayWrecked == vehicleWrecked) return;
        lastBatteryDisplayHP = batteryHP;
        lastBatteryDisplaySeconds = seconds;
        lastBatteryDisplayWrecked = vehicleWrecked;
        batteryStatusText.text = vehicleWrecked ? "" : IsEmpDisabled ?
            $"{seconds}s" : $"{batteryHP}/{MaxBatteryHP}";
    }

    internal PlayerInventory VehicleItems { get; set; }

    private float RamDamage(float impact01)
    {
        float damage = Mathf.Lerp(Mathf.Max(0f, minimumEnemyDamage), Mathf.Max(0f, maximumEnemyDamage), impact01);
        if (VehicleItems != null)
        {
            float speedKmh = Vector3.ProjectOnPlane(velocityBeforePhysicsStep, Vector3.up).magnitude * 3.6f;
            damage = VehicleItems.BoostRam(damage, speedKmh);
        }
        return damage + Mathf.Max(0f, vehicleThornsDamage) * carStats.ramThornsFraction;
    }

    // The car's pre-solver approach speed counts. A boss running into a parked car is not a ram.
    internal bool TryRamBoss(DestructibleEnemyStructure part, Vector3 point, Vector3 normal)
    {
        if (!enableVehicleImpactSystem || vehicleWrecked || !carRigidbody || !isActiveAndEnabled) return false;
        float approach = -Vector3.Dot(Vector3.ProjectOnPlane(velocityBeforePhysicsStep, Vector3.up), normal) * 3.6f;
        float minimum = Mathf.Max(0f, minimumRunOverSpeedKmh);
        if (approach <= 0f || approach < minimum) return false;
        float impact = Mathf.InverseLerp(minimum, Mathf.Max(minimum + .01f, maximumImpactSpeedKmh), approach);
        float damage = RamDamage(impact);
        if (damage <= 0f) return false;
        part.TakeDamage(damage, point, 0f, 0);
        if (!runOverFeedback) runOverFeedback = gameObject.AddComponent<VehicleRunOverFeedback>();
        runOverFeedback.Play(point, velocityBeforePhysicsStep, impact, part.IsDead);
        return true;
    }

    private void HandleEnemyImpact(Collision collision, HordeEnemy enemy)
    {
        if (!enableVehicleImpactSystem || vehicleWrecked || carRigidbody == null)
            return;

        if (enemy == null)
        {
            var part = collision.collider.GetComponentInParent<DestructibleEnemyStructure>();
            if (part && part.Boss)
            {
                for (int i = 0; i < collision.contactCount; i++)
                {
                    var hit = collision.GetContact(i);
                    part.Boss.VehicleContact(this, part, hit.point, hit.normal);
                }
            }
            return;
        }
        if (enemy.IsDead)
            return;

        if (landingSpeedKmh > 0f)
        {
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint hit = collision.GetContact(i);
                if (hit.normal.y < MinLandingNormalY) continue;
                RamEnemy(enemy, hit.point, landingSpeedKmh, true);
                return;
            }
        }

        float speed = GetSpeedTowardEnemyKmh(enemy);
        if (speed >= Mathf.Max(0f, minimumRunOverSpeedKmh))
            RamEnemy(enemy, collision.contactCount > 0 ? collision.GetContact(0).point : transform.position, speed, false);
        else if (!enemy.RecoveringFromLanding)
            HandleEnemyContactDamage(collision, enemy);
    }

    private void RamEnemy(HordeEnemy enemy, Vector3 impactPoint, float speedKmh, bool landing)
    {
        float minimumSpeed = Mathf.Max(0f, minimumRunOverSpeedKmh);
        float maximumSpeed = Mathf.Max(minimumSpeed + 0.01f, maximumImpactSpeedKmh);
        float impact01 = Mathf.InverseLerp(minimumSpeed, maximumSpeed, speedKmh);

        float enemyDamage = RamDamage(impact01);

        // Vehicle knockback upgrades power both the turret and ramming.
        float enemyKnockback = Mathf.Max(0f, carStats.turretKnockbackForce);

        // Push survivors out from under the car, even when the contact is on top of their head.
        bool registeredHit = enemy.ReceiveVehicleImpact(
            enemyDamage,
            landing ? carRigidbody.worldCenterOfMass : impactPoint,
            enemyKnockback,
            velocityBeforePhysicsStep,
            impact01,
            landing
        );

        if (!registeredHit)
            return;

        if (runOverFeedback == null)
            runOverFeedback = gameObject.AddComponent<VehicleRunOverFeedback>();
        bool ramKill = enemy.IsDead;
        runOverFeedback.Play(impactPoint, velocityBeforePhysicsStep, impact01, ramKill);

        float vehicleDamage = Mathf.Lerp(
            Mathf.Max(0f, maximumVehicleDamagePerHit - 10),
            Mathf.Max(0f, maximumVehicleDamagePerHit),
            impact01
        );

        vehicleDamage *= Mathf.Max(0f, enemy.VehicleImpactCarDamageMultiplier);
        if (VehicleItems != null)
            vehicleDamage *= VehicleItems.RamDamageTaken;

        // Run-over damage has its own per-enemy cooldown in HordeEnemy.
        // Do not modify contact-damage timers here.
        TakeVehicleDamage(vehicleDamage, null, impactPoint);
        if (ramKill && VehicleItems != null) VehicleItems.OnRamKill();
    }



    private void HandleEnemyContactDamage(Collision collision, HordeEnemy enemy)
    {
        float now = Time.time;

        // The first low-speed contact applies damage immediately. Each enemy then
        // receives its own repeating cooldown, independent of other enemies.
        if (!enemyContactStates.TryGetValue(enemy, out EnemyContactState state))
        {
            state = new EnemyContactState();
            enemyContactStates.Add(enemy, state);
        }

        state.lastContactTime = now;

        if (now < state.nextDamageTime)
            return;

        // The enemy is pressing against the vehicle at low speed.
        float damage = enemy.contactDamage *
                       enemy.vehicleContactDamageMultiplier;

        Vector3? contactPoint = collision.contactCount > 0
            ? (Vector3?)collision.GetContact(0).point : null;
        if (TakeVehicleDamage(damage, enemy, contactPoint))
        {
            state.nextDamageTime =
                now + Mathf.Max(0.05f, enemyContactDamageCooldown);
        }
    }

    private void CleanupEnemyContactStates()
    {
        if (enemyContactStates.Count == 0)
            return;

        float now = Time.time;
        staleEnemyContacts.Clear();

        foreach (KeyValuePair<HordeEnemy, EnemyContactState> pair in enemyContactStates)
        {
            HordeEnemy enemy = pair.Key;
            EnemyContactState state = pair.Value;

            if (enemy == null ||
                enemy.IsDead ||
                now - state.lastContactTime > EnemyContactForgetDelay)
            {
                staleEnemyContacts.Add(enemy);
            }
        }

        for (int i = 0; i < staleEnemyContacts.Count; i++)
            enemyContactStates.Remove(staleEnemyContacts[i]);
    }


    private float lastVehicleDamageAt = float.NegativeInfinity;

    private void ApplyVehicleDamage(float damage, Vector3? hitPoint = null, HordeEnemy attacker = null)
    {
        if (HasTarotProtection || !enableVehicleImpactSystem || vehicleWrecked || damage <= 0f)
            return;

        damage *= carStats.damageTakenMultiplier;
        if (damage > 0f) lastVehicleDamageAt = Time.time;
        currentVehicleHealth = Mathf.Max(0f, currentVehicleHealth - damage);

        PlayDamageFeedback(damage, hitPoint, attacker);

        if (currentVehicleHealth <= 0f)
            OnVehicleHealthDepleted();

        VehicleHealthChanged?.Invoke(currentVehicleHealth, maxVehicleHealth);
    }

    /// <summary>Repairs an operational vehicle. Only RespawnVehicle revives a wreck.</summary>
    public void RepairVehicle(float amount) => RestoreVehicleHealth(amount);

    internal void TickSolarPanel(float delay, float durabilityPerSecond)
    {
        if (!CanRepairVehicle || currentVehicleHealth >= MaxVehicleHealth) return;
        float lastCombat = lastVehicleDamageAt;
        if (vehicleTurret != null) lastCombat = Mathf.Max(lastCombat, vehicleTurret.LastFiredAt);
        float dt = Mathf.Min(Time.deltaTime, Time.time - lastCombat - delay);
        if (dt > 0f) RestoreVehicleHealth(dt * durabilityPerSecond, showFeedback: false);
    }

    internal float RestoreVehicleHealth(float amount, bool showFeedback = true, bool share = true)
    {
        if (!CanRepairVehicle || !(amount > 0f))
            return 0f;

        float maximum = MaxVehicleHealth;
        float next = Mathf.Min(maximum, currentVehicleHealth + amount);
        float restored = next - currentVehicleHealth;
        if (restored <= 0f)
            return 0f;

        currentVehicleHealth = next;
        if (share && VehicleItems != null) VehicleItems.ShareRepair(restored, showFeedback);
        if (next > maximum * 0.3f) ClearDamageSmoke();
        VehicleHealthChanged?.Invoke(currentVehicleHealth, maximum);
        if (showFeedback) VehicleHealthRestored?.Invoke(restored);
        return restored;
    }

    private void ClearDamageSmoke()
    {
        if (!severeDamageActive) return;
        severeDamageActive = false;
        if (severeDamageParticleEffect != null)
            severeDamageParticleEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    /// <summary>Fully heals the car, including a wreck, without instantiating a new one.</summary>
    public void RespawnVehicle()
    {
        if (fireTrail != null)
            fireTrail.BreakPath();

        if (vehicleTurret != null)
            vehicleTurret.RefillMagazine();

        bool wasWrecked = vehicleWrecked;
        UnlockParkingPosition();
        parkingBrakeEngaged = false;
        currentVehicleHealth = maxVehicleHealth;
        vehicleWrecked = false;
        ClearDamageSmoke();
        ResetBattery();
        enemyContactStates.Clear();
        staleEnemyContacts.Clear();

        if (wreckFire != null)
            wreckFire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        if (wasWrecked)
        {
            // The seat will enable driving again when the player enters.
            SetPlayerDrivingEnabled(false);
            ReleaseBrakes();
            if (vehicleTurret != null)
                vehicleTurret.enabled = turretWasEnabled;
            if (vehicleXPCollector != null)
                vehicleXPCollector.enabled = collectorWasEnabled;
        }

        VehicleHealthReset?.Invoke();
        VehicleHealthChanged?.Invoke(currentVehicleHealth, maxVehicleHealth);
    }

    /// <summary>Single, guarded transition from operational car to wreck.</summary>
    private void OnVehicleHealthDepleted()
    {
        if (vehicleWrecked)
            return;

        vehicleWrecked = true;
        currentVehicleHealth = 0f;
        ClearEMPShutdown();
        RefreshBatteryHUD();
        SetPlayerDrivingEnabled(false);
        enemyContactStates.Clear();
        staleEnemyContacts.Clear();

        if (vehicleTurret != null)
        {
            turretWasEnabled = vehicleTurret.enabled;
            vehicleTurret.enabled = false;
        }
        if (vehicleXPCollector != null)
        {
            collectorWasEnabled = vehicleXPCollector.enabled;
            vehicleXPCollector.enabled = false;
        }

        Vector3 blastCentre = GetExplosionCentre();
        if (HordeManager.Instance != null)
            HordeManager.Instance.DeployOrnamentBuddies(carStats, blastCentre);

        // The occupant is a child of the seat in the existing interactor.
        // Eject before dealing explosion damage so all player state is restored.
        foreach (PlayerVehicleInteractor occupant in GetComponentsInChildren<PlayerVehicleInteractor>(true))
        {
            if (occupant.currentCarController == this)
                EjectOccupant(occupant);
        }
        StopWreckDriving();

        if (VehicleItems != null) VehicleItems.OnCarWrecked();
        if (wreckFire != null)
            wreckFire.Play(true);

        // Stats are read at destruction time, so runtime upgrades apply immediately.
        float damage = carStats != null ? carStats.carExplosionDamage : 100f;
        float radius = carStats != null ? carStats.carExplosionDamageRange : 10f;
        GameObject prefab = carExplosionPrefab != null ? carExplosionPrefab :
            (playerRadio != null ? playerRadio.airstrikeExplosion : null);

        ExplosionUtility.Explode(prefab, blastCentre, blastCentre,
            radius, damage, carExplosionKnockback,
            Mathf.Max(0f, radius) / Mathf.Max(0.01f, carExplosionBaseVisualRadius),
            carExplosionLifetime);
    }

    private Vector3 GetExplosionCentre()
    {
        return carExplosionPoint != null ? carExplosionPoint.position :
            (carRigidbody != null ? carRigidbody.worldCenterOfMass : transform.position);
    }

    public void EjectOccupant(PlayerVehicleInteractor occupant)
    {
        if (vehicleWrecked && occupant != null)
            occupant.ForceEjectFromVehicle(this, GetExplosionCentre(), ejectionHorizontalSpeed, ejectionVerticalSpeed);
    }

    private void StopWreckDriving()
    {
        // A wreck or EMP can still apply its own braking without inheriting the parking lock.
        UnlockParkingPosition();
        parkingBrakeEngaged = false;
        CancelInvoke(nameof(DecelerateCar));
        CancelInvoke(nameof(RecoverTraction));
        deceleratingCar = false;
        throttleAxis = steeringAxis = driftingAxis = 0f;
        localVelocityX = localVelocityZ = 0f;
        isDrifting = isTractionLocked = false;

        // Restore original tyre grip immediately, even if the car died mid-drift.
        FLwheelFriction.extremumSlip = FLWextremumSlip;
        FRwheelFriction.extremumSlip = FRWextremumSlip;
        RLwheelFriction.extremumSlip = RLWextremumSlip;
        RRwheelFriction.extremumSlip = RRWextremumSlip;
        frontLeftCollider.sidewaysFriction = FLwheelFriction;
        frontRightCollider.sidewaysFriction = FRwheelFriction;
        rearLeftCollider.sidewaysFriction = RLwheelFriction;
        rearRightCollider.sidewaysFriction = RRwheelFriction;

        frontLeftCollider.steerAngle = frontRightCollider.steerAngle = 0f;
        ThrottleOff();

        if (carEngineSound != null) carEngineSound.Stop();
        if (tireScreechSound != null) tireScreechSound.Stop();
        if (exhaustParticles != null)
            exhaustParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (RLWParticleSystem != null) RLWParticleSystem.Stop();
        if (RRWParticleSystem != null) RRWParticleSystem.Stop();
        EndSkidSegment(ref rearLeftSkidSegment);
        EndSkidSegment(ref rearRightSkidSegment);
        SetBrakeLights(false);
    }

    void PlayCrashEffects(ParticleSystem particlePrefab, AudioClip sound, Vector3 impactPoint, Vector3 impactNormal)
    {
        if (particlePrefab != null)
        {
            Quaternion effectRotation = impactNormal.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(impactNormal.normalized)
                : Quaternion.identity;

            ParticleSystem spawnedParticles = Instantiate(particlePrefab, impactPoint, effectRotation);
            spawnedParticles.Play();

            // Crash particle prefabs should be non-looping. Keep the instance alive until its particles finish.
            ParticleSystem.MainModule main = spawnedParticles.main;
            float particleLifetime = main.duration + main.startLifetime.constantMax;
            Destroy(spawnedParticles.gameObject, Mathf.Max(0.1f, particleLifetime));
        }

        if (sound != null)
        {
            AudioManager.Play3D(sound, impactPoint, crashSoundVolume);
            //AudioSource.PlayClipAtPoint(sound, impactPoint, crashSoundVolume);
        }
    }

    private void ApplyDriveAssist()
    {
        if (!PlayerDrivingEnabled || parkingBrakeEngaged || carRigidbody == null || carStats == null ||
            carRigidbody.isKinematic || !HasRearWheelContact() ||
            GameInput.Held(GameAction.Handbrake)) return;

        bool reverse = GameInput.Held(GameAction.Reverse);
        if (GameInput.Held(GameAction.Accelerate) == reverse) return;
        float pressure = GameInput.Strength(reverse ? GameAction.Reverse : GameAction.Accelerate);
        ApplyLongitudinalAssist(reverse, pressure);
    }

    private void ApplyLongitudinalAssist(bool reverse, float pressure)
    {
        Vector3 direction = reverse ? -transform.forward : transform.forward;
        // Wheel RPM can spike under torque. Use road speed so wheelspin cannot cancel the bonus.
        float speed = Vector3.Dot(carRigidbody.velocity, direction);
        // Brake along the drivetrain only. Cap the correction at rest so it cannot launch the car.
        float assist = speed < 0f ? Mathf.Min(carStats.counterAcceleration * pressure, -speed / Time.fixedDeltaTime) : 0f;

        // Keep the existing launch assist through the last metre per second of rollback.
        // On slopes, gravity can otherwise keep the car just below zero indefinitely.
        float cutoff = Mathf.Min(reverse ? maxReverseSpeed : maxSpeed, carStats.launchFadeSpeedKph) / 3.6f;
        if (speed >= -1f && carStats.launchAcceleration > 0f && cutoff > 0f && speed < cutoff)
        {
            float fade = 1f - Mathf.SmoothStep(0f, 1f, speed / cutoff);
            float launch = Mathf.Min(carStats.EffectiveLaunchAcceleration * fade * pressure,
                (cutoff - speed) / Time.fixedDeltaTime);
            assist = Mathf.Max(assist, launch);
        }
        if (assist > 0f) carRigidbody.AddForce(direction * assist, ForceMode.Acceleration);
    }

    private void ApplyStabilityAssist()
    {
        if (carStats == null || carStats.stabilityAssist <= 0f || !PlayerDrivingEnabled ||
            parkingBrakeEngaged || isTractionLocked || driftingAxis > 0f ||
            GameInput.Held(GameAction.Handbrake) || !HasRearWheelContact()) return;

        // Measure the tail's motion, including yaw. A rolling rear axle can follow a
        // normal turn without sliding, even when the centre of mass moves sideways.
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        float speed = Vector3.Dot(carRigidbody.velocity, forward);
        float blend = Mathf.InverseLerp(2f, 8f, speed);
        if (blend <= 0f) return;

        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 axle = (rearLeftCollider.transform.position + rearRightCollider.transform.position) * 0.5f;
        // Keep the correction horizontal and at COM height to avoid rolling the car on bumps.
        axle.y = carRigidbody.worldCenterOfMass.y;
        float slip = Vector3.Dot(carRigidbody.GetPointVelocity(axle), right);
        float excess = Mathf.MoveTowards(slip, 0f, 0.35f);
        float correction = Mathf.Clamp(excess * 4f, -8f, 8f) * blend * carStats.stabilityAssist;
        carRigidbody.AddForceAtPosition(-right * correction, axle, ForceMode.Acceleration);
    }

    private void ApplyHighSpeedSteering()
    {
        if (carStats == null || carStats.highSpeedSteering <= 0f || !PlayerDrivingEnabled ||
            steeringAxis == 0f || maxSteeringAngle == 0 || parkingBrakeEngaged || isTractionLocked ||
            driftingAxis > 0f || GameInput.Held(GameAction.Handbrake) ||
            (!frontLeftCollider.isGrounded && !frontRightCollider.isGrounded)) return;

        float speed = SignedForwardSpeedKmh;
        float blend = Mathf.InverseLerp(40f, 90f, speed);
        if (blend <= 0f) return;

        if (motorcycle != null) motorcycle.Corner(steeringAxis, blend);

        // Help the front bite on turn-in. Ease out as yaw builds so holding the
        // stick doesn't keep adding rotation once the car is already turning.
        float turnRate = carRigidbody.angularVelocity.y * Mathf.Sign(steeringAxis);
        float targetLateralAcceleration = motorcycle != null ? motorcycle.TargetCornering : 18f; // m/s² at full steering input
        float turning = Mathf.Max(0f, turnRate) * (speed / 3.6f) / targetLateralAcceleration;
        float demand = Mathf.MoveTowards(steeringAxis, 0f, turning);
        Vector3 right = Vector3.Cross(Vector3.up, transform.forward).normalized;
        Vector3 axle = (frontLeftCollider.transform.position + frontRightCollider.transform.position) * 0.5f;
        axle.y = carRigidbody.worldCenterOfMass.y;
        float acceleration = demand * blend * carStats.highSpeedSteering * 10f;
        carRigidbody.AddForceAtPosition(right * acceleration, axle, ForceMode.Acceleration);
    }

    // Measure wheel contact independently of the driver, including unpiloted jumps.
    private float airborneSeconds;
    private bool WheelsOffGround => !vehicleWrecked && carRigidbody != null && !carRigidbody.isKinematic &&
        frontLeftCollider != null && frontRightCollider != null && rearLeftCollider != null && rearRightCollider != null &&
        !frontLeftCollider.isGrounded && !frontRightCollider.isGrounded && !HasRearWheelContact();

    internal bool IsAirborneFor(float seconds) =>
        isActiveAndEnabled && airborneSeconds >= seconds && WheelsOffGround;

    void FixedUpdate()
    {
        float previousAirTime = airborneSeconds;
        airborneSeconds = WheelsOffGround ? airborneSeconds + Time.fixedDeltaTime : 0f;
        if (tireTrails != null)
        {
            if (!useEffects || vehicleWrecked || carRigidbody == null || carRigidbody.isKinematic || airborneSeconds > 0f)
                tireTrails.BreakTracks();
            else
                tireTrails.Tick(this, carRigidbody.velocity, previousAirTime, motorcycle);
        }
        // Cache the pre-solver velocity for collision damage.
        if (carRigidbody != null)
            velocityBeforePhysicsStep = carRigidbody.velocity;

        // A landing can be directly above the target or over the rear axle.
        // Count full speed only on downward travel and a top-facing contact.
        landingSpeedKmh = 0f;
        if (enableVehicleImpactSystem && !vehicleWrecked && carRigidbody != null &&
            velocityBeforePhysicsStep.y < -minimumLandingSpeed)
        {
            float speed = velocityBeforePhysicsStep.magnitude * 3.6f;
            if (speed >= minimumRunOverSpeedKmh) landingSpeedKmh = speed;
        }
        if (landingSpeedKmh > 0f)
        {
            CheckWheelLanding(frontLeftCollider);
            CheckWheelLanding(frontRightCollider);
            CheckWheelLanding(rearLeftCollider);
            CheckWheelLanding(rearRightCollider);
        }

        CleanupEnemyContactStates();
        FixedUpdateParkingBrake();
        if (motorcycle != null && !parkingPositionLocked)
            motorcycle.Balance(steeringAxis, airborneSeconds > 0f);
        ApplyDriveAssist();
        ApplyStabilityAssist();
        if (airborneSeconds > .15f && RunLoadout.Desert != null && PlayerDrivingEnabled)
            SteadyDuneJump(RunLoadout.Desert.jumpAssist);
        ApplyHighSpeedSteering();
        if (fireTrail != null)
            fireTrail.Tick(this);
    }

    // A long dune takeoff can leave the rear axle rotating the car past vertical.
    // Follow the flight arc slightly without steering or adding lift.
    private void SteadyDuneJump(float strength)
    {
        if (strength <= 0f) return;
        Vector3 velocity = carRigidbody.velocity;
        Vector3 travel = Vector3.ProjectOnPlane(velocity, Vector3.up);
        if (travel.sqrMagnitude < 25f) return;

        float pitch = Mathf.Clamp(velocity.y * .024f, -.26f, .26f);
        Vector3 desiredUp = (Vector3.up - travel.normalized * pitch).normalized;
        Vector3 tilt = Vector3.Cross(transform.up, desiredUp);
        Vector3 spin = Vector3.ProjectOnPlane(carRigidbody.angularVelocity, Vector3.up);
        float blend = strength * Mathf.InverseLerp(.15f, .45f, airborneSeconds);
        carRigidbody.AddTorque((tilt * 13f - spin * 6f) * blend, ForceMode.Acceleration);
    }

    // Update is called once per frame
    void Update()
    {
        if (Time.timeScale <= 0f)
        {
            // The scaled CarSounds timer stops ticking while the engine loop keeps playing.
            if (carEngineSound != null && carEngineSound.isPlaying)
            {
                carEngineSound.Pause();
                enginePaused = true;
            }

            if (tireScreechSound != null && tireScreechSound.isPlaying)
            {
                tireScreechSound.Stop();
            }

            return;
        }

        if (enginePaused)
        {
            enginePaused = false;
            if (useSounds && !vehicleWrecked && !IsEmpDisabled && carEngineSound != null)
                carEngineSound.UnPause();
        }

        if (vehicleHealthInitialized &&
    currentVehicleHealth > maxVehicleHealth)
        {
            currentVehicleHealth = maxVehicleHealth;

            VehicleHealthChanged?.Invoke(
                currentVehicleHealth,
                maxVehicleHealth
            );
        }

        if (!vehicleWrecked && currentVehicleHealth <= 0f)
        {
            OnVehicleHealthDepleted();
            VehicleHealthChanged?.Invoke(currentVehicleHealth, maxVehicleHealth);
        }

        if (IsEmpDisabled && Time.time >= empDisabledUntil && !vehicleWrecked)
            ResetBattery();
        RefreshBatteryHUD();

        // Toggle once per press, only while the player is actually driving.
        if (playerDrivingEnabled && !vehicleWrecked && !IsEmpDisabled &&
            GameInput.Down(GameAction.ParkingBrake) && HasPlayerInDriverSeat())
            SetParkingBrake(!parkingBrakeEngaged);

        // Keep the optional legacy parking indicator synchronized even during EMP/wreck.
        if (parkBrakeIcon != null && parkBrakeIcon.activeSelf != parkingBrakeEngaged)
            parkBrakeIcon.SetActive(parkingBrakeEngaged);

        if (vehicleWrecked || IsEmpDisabled)
        {
            // Keep the wreck/EMP car physically present and its wheel meshes synchronized.
            carSpeed = carRigidbody.velocity.magnitude * 3.6f;
            AnimateWheelMeshes();
            return;
        }

        //CAR DATA

        // Legacy wheel-derived drivetrain value. HUD uses ActualSpeedKmh instead.
        carSpeed = (2 * Mathf.PI * frontLeftCollider.radius * frontLeftCollider.rpm * 60) / 1000;
        // Save the local velocity of the car in the x axis. Used to know if the car is drifting.
        localVelocityX = transform.InverseTransformDirection(carRigidbody.velocity).x;
        // Save the local velocity of the car in the z axis. Used to know if the car is going forward or backwards.
        localVelocityZ = transform.InverseTransformDirection(carRigidbody.velocity).z;

        // Resolve driving input once for the drivetrain, audio and effects.
        bool forwardInput = playerDrivingEnabled && GameInput.Held(GameAction.Accelerate);
        bool reverseInput = playerDrivingEnabled && GameInput.Held(GameAction.Reverse);
        bool handbrakeInput = playerDrivingEnabled && GameInput.Held(GameAction.Handbrake);

        // Starting to drive automatically disengages the parking brake.
        // The seat check prevents input from controlling an unoccupied car.
        if (parkingBrakeEngaged && (forwardInput || reverseInput) &&
            HasPlayerInDriverSeat())
            SetParkingBrake(false);

        // Pressing the opposite direction while moving first applies the brakes in this controller.
        bool engineUnderThrottle = (forwardInput && localVelocityZ >= -1f) ||
                                   (reverseInput && localVelocityZ <= 1f);
        bool gasInput = forwardInput && localVelocityZ >= -1f;
        bool brakingInput = handbrakeInput ||
                            (forwardInput && localVelocityZ < -1f) ||
                            (reverseInput && localVelocityZ > 1f);

        UpdateEngineSoundPitch(engineUnderThrottle && !parkingBrakeEngaged);
        UpdateExhaustParticles(gasInput);
        SetBrakeLights(brakingInput);

        // Parking overrides throttle, steering and deceleration while engaged.
        // Keep wheel meshes and speed readout updating as the car slows down.
        if (parkingBrakeEngaged)
        {
            CancelInvoke(nameof(DecelerateCar));
            deceleratingCar = false;
            ApplyParkingBrake();
            UpdateExhaustParticles(false);
            SetBrakeLights(true);
            if (isTractionLocked) RecoverTraction();
            // Parking bypasses the driving methods that normally refresh drift feedback.
            isDrifting = !parkingPositionLocked && Mathf.Abs(localVelocityX) > 2.5f && HasRearWheelContact();
            DriftCarPS();
            if (!isDrifting && tireScreechSound != null && tireScreechSound.isPlaying)
                tireScreechSound.Stop();
            AnimateWheelMeshes();
            return;
        }

        //CAR PHYSICS

        // Preserve the ramp rates while following analog trigger and steering targets.
        if (forwardInput)
        {
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            DriveForward(GameInput.Strength(GameAction.Accelerate));
        }
        if (reverseInput)
        {
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            DriveReverse(GameInput.Strength(GameAction.Reverse));
        }

        float steering = playerDrivingEnabled
            ? GameInput.Strength(GameAction.SteerRight) - GameInput.Strength(GameAction.SteerLeft) : 0f;
        if (steering != 0f) Steer(steering);
        if (handbrakeInput)
        {
            CancelInvoke("DecelerateCar");
            deceleratingCar = false;
            Handbrake();
        }
        if (playerDrivingEnabled && GameInput.Up(GameAction.Handbrake))
        {
            RecoverTraction();
        }
        if (!reverseInput && !forwardInput)
        {
            ThrottleOff();
        }
        if (!reverseInput && !forwardInput && !handbrakeInput && !deceleratingCar)
        {
            InvokeRepeating("DecelerateCar", 0f, 0.1f);
            deceleratingCar = true;
        }
        if (steering == 0f && (steeringAxis != 0f || frontLeftCollider.steerAngle != 0f))
        {
            ResetSteeringAngle();
        }

        // We call the method AnimateWheelMeshes() in order to match the wheel collider movements with the 3D meshes of the wheels.
        AnimateWheelMeshes();

    }

    void UpdateEngineSoundPitch(bool engineUnderThrottle)
    {
        if (!useSounds || carEngineSound == null)
        {
            return;
        }

        float targetPitch = initialCarEngineSoundPitch;
        if (engineUnderThrottle && carRigidbody != null)
        {
            targetPitch += carRigidbody.velocity.magnitude / 25f;
        }
        else if (!playerDrivingEnabled)
        {
            // Use horizontal speed so a vertical launch doesn't rev the unattended engine.
            targetPitch += ActualSpeedKmh / 3.6f / 25f * unoccupiedCoastPitch;
        }

        float responseSpeed = engineUnderThrottle ? enginePitchRiseSpeed : enginePitchReturnSpeed;
        carEngineSound.pitch = Mathf.MoveTowards(
            carEngineSound.pitch,
            targetPitch,
            Mathf.Max(0.1f, responseSpeed) * Time.deltaTime);
    }

    // Start/stop exhaust emission based on the forward throttle input.
    void UpdateExhaustParticles(bool shouldEmit)
    {
        if (exhaustParticles == null)
        {
            return;
        }

        if (shouldEmit)
        {
            if (!exhaustParticles.isEmitting)
            {
                var emission = exhaustParticles.emission;

                if (carSpeed < 50)
                {
                    emission.rateOverTime = 25f;
                }
                else if (carSpeed <= 75)
                {
                    emission.rateOverTime = 75f;
                }
                else
                {
                    emission.rateOverTime = 175f;
                }

                exhaustParticles.Play(true);
            }
        }
        else if (exhaustParticles.isEmitting)
        {
            // Stop new emission, allowing already spawned particles to fade naturally.
            exhaustParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    // The assigned objects should contain only brake-specific visuals/lights.
    void SetBrakeLights(bool shouldBeOn)
    {
        if (rearBrakeLights == null)
        {
            return;
        }

        for (int i = 0; i < rearBrakeLights.Length; i++)
        {
            GameObject brakeLight = rearBrakeLights[i];
            if (brakeLight != null && brakeLight.activeSelf != shouldBeOn)
            {
                brakeLight.SetActive(shouldBeOn);
            }
        }
    }

    // Optional standalone TMP speed output. Do not assign the meter's text here.
    public void CarSpeedUI()
    {
        if (useUI && carSpeedText != null)
        {
            int speed = Mathf.RoundToInt(ActualSpeedKmh);
            carSpeedText.SetText("{0:0}", speed);
        }
    }

    public void CarSounds()
    {
        if (Time.timeScale <= 0f || enginePaused || vehicleWrecked || IsEmpDisabled) return;
        if (useSounds)
        {
            if (Time.timeSinceLevelLoad >= engineStartupDelay && carEngineSound != null && !carEngineSound.isPlaying)
                carEngineSound.Play();

            bool hasRearWheelContact = HasRearWheelContact();
            try
            {
                if (hasRearWheelContact && (isDrifting || (isTractionLocked && Mathf.Abs(carSpeed) > 12f)))
                {
                    if (tireScreechSound != null && !tireScreechSound.isPlaying)
                    {
                        tireScreechSound.Play();
                    }
                }
                else if (!hasRearWheelContact || (!isDrifting && (!isTractionLocked || Mathf.Abs(carSpeed) < 12f)))
                {
                    if (tireScreechSound != null && tireScreechSound.isPlaying)
                    {
                        tireScreechSound.Stop();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning(ex);
            }
        }
        else if (!useSounds)
        {
            if (carEngineSound != null && carEngineSound.isPlaying)
            {
                carEngineSound.Stop();
            }
            if (tireScreechSound != null && tireScreechSound.isPlaying)
            {
                tireScreechSound.Stop();
            }
        }

    }

    //
    //STEERING METHODS
    //

    //The following method turns the front car wheels to the left. The speed of this movement will depend on the steeringSpeed variable.
    public void TurnLeft() => Steer(-1f);
    public void TurnRight() => Steer(1f);

    private void Steer(float target)
    {
        if (vehicleWrecked || IsEmpDisabled) return;
        steeringAxis = Mathf.MoveTowards(steeringAxis, target, Time.deltaTime * 10f * steeringSpeed);
        var steeringAngle = steeringAxis * maxSteeringAngle;
        if (motorcycle != null) steeringAngle *= motorcycle.SteeringScale(ActualSpeedKmh);
        if (steeringAxis == 0f && Mathf.Abs(frontLeftCollider.steerAngle) < .05f)
        {
            frontLeftCollider.steerAngle = frontRightCollider.steerAngle = 0f;
            return;
        }
        frontLeftCollider.steerAngle = Mathf.Lerp(frontLeftCollider.steerAngle, steeringAngle, steeringSpeed);
        frontRightCollider.steerAngle = Mathf.Lerp(frontRightCollider.steerAngle, steeringAngle, steeringSpeed);
    }

    public void ResetSteeringAngle() => Steer(0f);

    // This method matches both the position and rotation of the WheelColliders with the WheelMeshes.
    void AnimateWheelMeshes()
    {
        if (motorcycle != null)
        {
            motorcycle.AnimateWheels();
            return;
        }
        try
        {
            Quaternion FLWRotation;
            Vector3 FLWPosition;
            frontLeftCollider.GetWorldPose(out FLWPosition, out FLWRotation);
            frontLeftMesh.transform.position = FLWPosition;
            frontLeftMesh.transform.rotation = FLWRotation;

            Quaternion FRWRotation;
            Vector3 FRWPosition;
            frontRightCollider.GetWorldPose(out FRWPosition, out FRWRotation);
            frontRightMesh.transform.position = FRWPosition;
            frontRightMesh.transform.rotation = FRWRotation;

            Quaternion RLWRotation;
            Vector3 RLWPosition;
            rearLeftCollider.GetWorldPose(out RLWPosition, out RLWRotation);
            rearLeftMesh.transform.position = RLWPosition;
            rearLeftMesh.transform.rotation = RLWRotation;

            Quaternion RRWRotation;
            Vector3 RRWPosition;
            rearRightCollider.GetWorldPose(out RRWPosition, out RRWRotation);
            rearRightMesh.transform.position = RRWPosition;
            rearRightMesh.transform.rotation = RRWRotation;
        }
        catch (Exception ex)
        {
            Debug.LogWarning(ex);
        }
    }

    //
    //ENGINE AND BRAKING METHODS
    //

    // This method apply positive torque to the wheels in order to go forward.
    public void GoForward() => DriveForward(1f);

    private void DriveForward(float pressure)
    {
        if (vehicleWrecked || IsEmpDisabled) return;
        //If the forces aplied to the rigidbody in the 'x' asis are greater than
        //3f, it means that the car is losing traction, then the car will start emitting particle systems.
        if (Mathf.Abs(localVelocityX) > 2.5f)
        {
            isDrifting = true;
            DriftCarPS();
        }
        else
        {
            isDrifting = false;
            DriftCarPS();
        }
        // The following part sets the throttle power to 1 smoothly.
        throttleAxis = Mathf.MoveTowards(Mathf.Max(0f, throttleAxis), pressure, Time.deltaTime * 3f);
        // Use the wheel brakes until launch assist takes over at walking speed.
        if (localVelocityZ < -1f)
        {
            ApplyBrakes(pressure);
        }
        else
        {
            // Clear any brake torque left over from a direction change before driving
            // or limiting the motor torque at maximum speed.
            ReleaseBrakes();
            if (Mathf.RoundToInt(carSpeed) < maxSpeed)
            {
                // Vehicle health never modifies the driving response.
                float motorTorque = (accelerationMultiplier * 85f) * throttleAxis;
                frontLeftCollider.motorTorque = motorTorque;
                frontRightCollider.motorTorque = motorTorque;
                rearLeftCollider.motorTorque = motorTorque;
                rearRightCollider.motorTorque = motorTorque;
            }
            else
            {
                // If the maxSpeed has been reached, then stop applying torque to the wheels.
                // IMPORTANT: The maxSpeed variable should be considered as an approximation; the speed of the car
                // could be a bit higher than expected.
                frontLeftCollider.motorTorque = 0;
                frontRightCollider.motorTorque = 0;
                rearLeftCollider.motorTorque = 0;
                rearRightCollider.motorTorque = 0;
            }
        }
    }

    // This method apply negative torque to the wheels in order to go backwards.
    public void GoReverse() => DriveReverse(1f);

    private void DriveReverse(float pressure)
    {
        if (vehicleWrecked || IsEmpDisabled) return;
        //If the forces aplied to the rigidbody in the 'x' asis are greater than
        //3f, it means that the car is losing traction, then the car will start emitting particle systems.
        if (Mathf.Abs(localVelocityX) > 2.5f)
        {
            isDrifting = true;
            DriftCarPS();
        }
        else
        {
            isDrifting = false;
            DriftCarPS();
        }
        // The following part sets the throttle power to -1 smoothly.
        throttleAxis = Mathf.MoveTowards(Mathf.Min(0f, throttleAxis), -pressure, Time.deltaTime * 6f);
        // Use the same transition when reversing.
        if (localVelocityZ > 1f)
        {
            ApplyBrakes(pressure);
        }
        else
        {
            // Clear any brake torque left over from a direction change before driving
            // or limiting the motor torque at maximum reverse speed.
            ReleaseBrakes();
            if (Mathf.Abs(Mathf.RoundToInt(carSpeed)) < maxReverseSpeed)
            {
                // Vehicle health never modifies the driving response.
                float motorTorque = (accelerationMultiplier * 50f) * throttleAxis;
                frontLeftCollider.motorTorque = motorTorque;
                frontRightCollider.motorTorque = motorTorque;
                rearLeftCollider.motorTorque = motorTorque;
                rearRightCollider.motorTorque = motorTorque;
            }
            else
            {
                //If the maxReverseSpeed has been reached, then stop applying torque to the wheels.
                // IMPORTANT: The maxReverseSpeed variable should be considered as an approximation; the speed of the car
                // could be a bit higher than expected.
                frontLeftCollider.motorTorque = 0;
                frontRightCollider.motorTorque = 0;
                rearLeftCollider.motorTorque = 0;
                rearRightCollider.motorTorque = 0;
            }
        }
    }

    //The following function set the motor torque to 0 (in case the user is not pressing either W or S).
    public void ThrottleOff()
    {
        frontLeftCollider.motorTorque = 0f;
        frontRightCollider.motorTorque = 0f;
        rearLeftCollider.motorTorque = 0f;
        rearRightCollider.motorTorque = 0f;
        if (vehicleWrecked || IsEmpDisabled)
            Brakes();
        else if (parkingBrakeEngaged)
            ApplyParkingBrake();
        else
            ReleaseBrakes();
    }

    // Clears service-brake torque when the controller is no longer braking.
    void ReleaseBrakes()
    {
        if (parkingBrakeEngaged) { ApplyParkingBrake(); return; }
        frontLeftCollider.brakeTorque = 0f;
        frontRightCollider.brakeTorque = 0f;
        rearLeftCollider.brakeTorque = 0f;
        rearRightCollider.brakeTorque = 0f;
    }

    // The following method decelerates the speed of the car according to the decelerationMultiplier variable, where
    // 1 is the slowest and 10 is the fastest deceleration. This method is called by the function InvokeRepeating,
    // usually every 0.1f when the user is not pressing W (throttle), S (reverse) or Space bar (handbrake).
    public void DecelerateCar()
    {
        if (vehicleWrecked || IsEmpDisabled || parkingBrakeEngaged) return;
        if (Mathf.Abs(localVelocityX) > 2.5f)
        {
            isDrifting = true;
            DriftCarPS();
        }
        else
        {
            isDrifting = false;
            DriftCarPS();
        }
        // The following part resets the throttle power to 0 smoothly.
        if (throttleAxis != 0f)
        {
            if (throttleAxis > 0f)
            {
                throttleAxis = throttleAxis - (Time.deltaTime * 10f);
            }
            else if (throttleAxis < 0f)
            {
                throttleAxis = throttleAxis + (Time.deltaTime * 10f);
            }
            if (Mathf.Abs(throttleAxis) < 0.15f)
            {
                throttleAxis = 0f;
            }
        }
        carRigidbody.velocity = carRigidbody.velocity * (1f / (1f + (0.025f * decelerationMultiplier)));
        // Since we want to decelerate the car, we are going to remove the torque from the wheels of the car.
        frontLeftCollider.motorTorque = 0f;
        frontRightCollider.motorTorque = 0f;
        rearLeftCollider.motorTorque = 0f;
        rearRightCollider.motorTorque = 0f;
        ReleaseBrakes();
        // If the magnitude of the car's velocity is less than 0.25f (very slow velocity), then stop the car completely and
        // also cancel the invoke of this method.
        if (carRigidbody.velocity.magnitude < 0.25f)
        {
            carRigidbody.velocity = Vector3.zero;
            // Deceleration stops ticking here. Don't carry partial throttle into the next launch.
            throttleAxis = 0f;
            CancelInvoke("DecelerateCar");
        }
    }

    // This function applies brake torque to the wheels according to the brake force given by the user.
    public void Brakes() => ApplyBrakes(1f);

    private void ApplyBrakes(float pressure)
    {
        // Do not apply drive torque and braking torque at the same time when
        // changing between forward and reverse.
        frontLeftCollider.motorTorque = 0f;
        frontRightCollider.motorTorque = 0f;
        rearLeftCollider.motorTorque = 0f;
        rearRightCollider.motorTorque = 0f;

        frontLeftCollider.brakeTorque = brakeForce * pressure;
        frontRightCollider.brakeTorque = brakeForce * pressure;
        rearLeftCollider.brakeTorque = brakeForce * pressure;
        rearRightCollider.brakeTorque = brakeForce * pressure;
    }

    // This function is used to make the car lose traction. By using this, the car will start drifting. The amount of traction lost
    // will depend on the handbrakeDriftMultiplier variable. If this value is small, then the car will not drift too much, but if
    // it is high, then you could make the car to feel like going on ice.
    public void Handbrake()
    {
        if (vehicleWrecked || IsEmpDisabled) return;
        CancelInvoke("RecoverTraction");
        // We are going to start losing traction smoothly, there is were our 'driftingAxis' variable takes
        // place. This variable will start from 0 and will reach a top value of 1, which means that the maximum
        // drifting value has been reached. It will increase smoothly by using the variable Time.deltaTime.
        driftingAxis = driftingAxis + (Time.deltaTime);
        float secureStartingPoint = driftingAxis * FLWextremumSlip * handbrakeDriftMultiplier;

        if (secureStartingPoint < FLWextremumSlip)
        {
            driftingAxis = FLWextremumSlip / (FLWextremumSlip * handbrakeDriftMultiplier);
        }
        if (driftingAxis > 1f)
        {
            driftingAxis = 1f;
        }
        //If the forces aplied to the rigidbody in the 'x' asis are greater than
        //3f, it means that the car lost its traction, then the car will start emitting particle systems.
        if (Mathf.Abs(localVelocityX) > 2.5f)
        {
            isDrifting = true;
        }
        else
        {
            isDrifting = false;
        }
        //If the 'driftingAxis' value is not 1f, it means that the wheels have not reach their maximum drifting
        //value, so, we are going to continue increasing the sideways friction of the wheels until driftingAxis
        // = 1f.
        if (driftingAxis < 1f)
        {
            FLwheelFriction.extremumSlip = FLWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
            frontLeftCollider.sidewaysFriction = FLwheelFriction;

            FRwheelFriction.extremumSlip = FRWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
            frontRightCollider.sidewaysFriction = FRwheelFriction;

            RLwheelFriction.extremumSlip = RLWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
            rearLeftCollider.sidewaysFriction = RLwheelFriction;

            RRwheelFriction.extremumSlip = RRWextremumSlip * handbrakeDriftMultiplier * driftingAxis;
            rearRightCollider.sidewaysFriction = RRwheelFriction;
        }

        // Whenever the player uses the handbrake, it means that the wheels are locked, so we set 'isTractionLocked = true'
        // and, as a consequense, the car starts to emit trails to simulate the wheel skids.
        isTractionLocked = true;
        DriftCarPS();

    }

    // Tire smoke follows the current drift state.
    public void DriftCarPS()
    {
        if (vehicleWrecked || IsEmpDisabled) return;

        bool emit = useEffects && isDrifting;
        SetTireSmoke(RLWParticleSystem, emit);
        SetTireSmoke(RRWParticleSystem, emit);
    }

    private static void SetTireSmoke(ParticleSystem smoke, bool emit)
    {
        if (smoke == null)
            return;

        if (emit && !smoke.isEmitting)
            smoke.Play();
        else if (!emit && smoke.isPlaying)
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    private void LateUpdate()
    {
        if (Time.timeScale <= 0f)
            return;

        if (tireScreechSound != null && tireScreechSound.isPlaying && !HasRearWheelContact())
            tireScreechSound.Stop();

        bool skidding = useEffects && !vehicleWrecked && !IsEmpDisabled && !parkingBrakeEngaged &&
                        (isTractionLocked || Mathf.Abs(localVelocityX) > 5f) && Mathf.Abs(carSpeed) > 12f;
        UpdateSkidSegment(rearLeftCollider, RLWTireSkid, skidding, ref rearLeftSkidSegment);
        UpdateSkidSegment(rearRightCollider, RRWTireSkid, skidding, ref rearRightSkidSegment);
    }

    private bool HasRearWheelContact()
    {
        return (rearLeftCollider != null && rearLeftCollider.isGrounded) ||
               (rearRightCollider != null && rearRightCollider.isGrounded);
    }

    private static void UpdateSkidSegment(WheelCollider wheel, TrailRenderer source, bool skidding,
        ref TrailRenderer segment)
    {
        if (!skidding || source == null || !source.gameObject.activeInHierarchy ||
            wheel == null || !wheel.isGrounded)
        {
            EndSkidSegment(ref segment);
            return;
        }

        Transform anchor = source.transform;
        if (segment == null)
        {
            // Unparented segments stay at their last grounded position when the wheel lifts.
            segment = Instantiate(source, anchor.position, anchor.rotation);
            segment.transform.localScale = anchor.lossyScale;
            segment.autodestruct = false;
            segment.Clear();
            segment.emitting = true;
            segment.enabled = true;
        }
        else
        {
            segment.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
        }
    }

    private static void EndSkidSegment(ref TrailRenderer segment)
    {
        if (segment == null)
            return;

        segment.emitting = false;
        Destroy(segment.gameObject, segment.time);
        segment = null;
    }

    // This function is used to recover the traction of the car when the user has stopped using the car's handbrake.
    public void RecoverTraction()
    {
        if (vehicleWrecked || IsEmpDisabled) return;
        // Keep only one scheduled recovery call, even if this method is triggered
        // from more than one input path.
        CancelInvoke(nameof(RecoverTraction));
        isTractionLocked = false;

        driftingAxis = Mathf.Max(0f, driftingAxis - (Time.deltaTime / 1.5f));
        float driftMultiplier = Mathf.Max(1f, handbrakeDriftMultiplier);
        float minimumDriftingAxis = 1f / driftMultiplier;

        // Reduce the slip toward its original value without ever dropping below
        // the car's normal grip during the final recovery step.
        if (driftingAxis > minimumDriftingAxis)
        {
            FLwheelFriction.extremumSlip = FLWextremumSlip * driftMultiplier * driftingAxis;
            frontLeftCollider.sidewaysFriction = FLwheelFriction;

            FRwheelFriction.extremumSlip = FRWextremumSlip * driftMultiplier * driftingAxis;
            frontRightCollider.sidewaysFriction = FRwheelFriction;

            RLwheelFriction.extremumSlip = RLWextremumSlip * driftMultiplier * driftingAxis;
            rearLeftCollider.sidewaysFriction = RLwheelFriction;

            RRwheelFriction.extremumSlip = RRWextremumSlip * driftMultiplier * driftingAxis;
            rearRightCollider.sidewaysFriction = RRwheelFriction;

            // Schedule exactly one next step until traction recovery completes.
            Invoke(nameof(RecoverTraction), Mathf.Max(Time.deltaTime, 0.01f));
        }
        else
        {
            // Restore each wheel's original slip exactly once recovery is complete.
            FLwheelFriction.extremumSlip = FLWextremumSlip;
            frontLeftCollider.sidewaysFriction = FLwheelFriction;

            FRwheelFriction.extremumSlip = FRWextremumSlip;
            frontRightCollider.sidewaysFriction = FRwheelFriction;

            RLwheelFriction.extremumSlip = RLWextremumSlip;
            rearLeftCollider.sidewaysFriction = RLwheelFriction;

            RRwheelFriction.extremumSlip = RRWextremumSlip;
            rearRightCollider.sidewaysFriction = RRwheelFriction;

            driftingAxis = 0f;
        }
    }

    internal void LaunchFromAirstrike(Vector3 impulse)
    {
        if (TryApplyChunkyLaunch(Vector3.up * impulse.y, Vector3.zero))
            StartCoroutine(ApplyBlastPush(Vector3.ProjectOnPlane(impulse, Vector3.up)));
    }

    private IEnumerator ApplyBlastPush(Vector3 horizontal)
    {
        // A grounded WheelCollider can absorb most of a sideways velocity change.
        // Let the lift unload the suspension before pushing the vehicle outwards.
        var step = new WaitForFixedUpdate();
        for (int i = 0; i < 5; i++)
        {
            yield return step;
            if (!isActiveAndEnabled || vehicleWrecked || carRigidbody == null ||
                carRigidbody.isKinematic || parkingBrakeEngaged) yield break;
            if (!HasRearWheelContact() && !frontLeftCollider.isGrounded && !frontRightCollider.isGrounded)
                break;
        }
        carRigidbody.AddForce(horizontal, ForceMode.VelocityChange);
    }

    // Short car-wide immunity prevents several Chunkies hitting on the same
    // physics step from adding unbounded impulses. Per-Chunky cooldown is separate.
    private float nextChunkyLaunchTime;
    private const float ChunkyLaunchGraceSeconds = 0.75f;

    /// <summary>
    /// External one-shot launch, in world-space velocity changes (m/s and rad/s).
    /// Not a damage path. Leaves contact damage, car thorns, and EMP intact.
    /// </summary>
    public bool TryApplyChunkyLaunch(Vector3 velocityChange, Vector3 angularVelocityChange)
    {
        if (HasTarotProtection || !isActiveAndEnabled || !enableVehicleImpactSystem || vehicleWrecked ||
            carRigidbody == null || carRigidbody.isKinematic ||
            Time.time < nextChunkyLaunchTime)
            return false;

        ReleaseParkingForLaunch();

        nextChunkyLaunchTime = Time.time + ChunkyLaunchGraceSeconds;
        carRigidbody.WakeUp();
        carRigidbody.AddForce(velocityChange, ForceMode.VelocityChange);
        carRigidbody.AddTorque(angularVelocityChange, ForceMode.VelocityChange);
        return true;
    }

    // Parked vehicles use FreezeAll, including when nobody is driving.
    internal void ReleaseParkingForLaunch()
    {
        if (!parkingBrakeEngaged && !parkingPositionLocked) return;
        parkingBrakeEngaged = false;
        UnlockParkingPosition();
        if (!IsEmpDisabled) ReleaseBrakes();
    }

    /// <summary>
    /// Applies external damage to the vehicle.
    /// Returns false when the vehicle cannot accept any more damage.
    /// </summary>
    public bool TakeVehicleDamage(float damage, HordeEnemy attacker = null, Vector3? hitPoint = null)
    {
        if (HasTarotProtection || !enableVehicleImpactSystem ||
            vehicleWrecked ||
            currentVehicleHealth <= 0f ||
            (attacker != null && attacker.IsEMP) ||
            damage <= 0f)
        {
            return false;
        }

        ApplyVehicleDamage(damage, hitPoint, attacker);

        // Car thorns: retaliate against the enemy that damaged the car.
        if (attacker != null &&
            !attacker.IsDead &&
            vehicleThornsDamage > 0f)
        {
            attacker.ReceiveThornsDamage(vehicleThornsDamage);
        }

        return true;
    }

    private void PlayDamageFeedback(float damage = 0f, Vector3? hitPoint = null, HordeEnemy attacker = null)
    {
        Vector3 point = ResolveDamagePoint(hitPoint, attacker);
        Vector3 outward = point - transform.position;
        if (outward.sqrMagnitude < .01f) outward = transform.right;

        // Play hit sound
        if (damageSound != null)
            AudioManager.Play3D(damageSound, point, 1, 1, 1, 100);

        // Keep the existing smoke as a secondary layer, located at the hit.
        if (damageParticles != null)
        {
            damageParticles.transform.position = point + Vector3.up * .15f;
            damageParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            damageParticles.Play(true);
        }

        if (damageHitVfx != null)
            damageHitVfx.Burst(point, outward,
                maxVehicleHealth > 0f ? damage / (maxVehicleHealth * .12f) : 0f);

        if (!severeDamageActive)
        {
            if (currentVehicleHealth / carStats.maxVehicleHealth <= 0.3f)
            {
                severeDamageActive = true;
                if (severeDamageParticleEffect != null) severeDamageParticleEffect.Play();
                if (carEngineSound != null && severeDamageSounds != null && severeDamageSounds.Length > 0)
                {
                    AudioClip clip = severeDamageSounds[UnityEngine.Random.Range(0, severeDamageSounds.Length)];
                    if (clip != null) carEngineSound.PlayOneShot(clip);
                }
            }
        }
    }

    private Vector3 ResolveDamagePoint(Vector3? hitPoint, HordeEnemy attacker)
    {
        // Lift collision contacts slightly so the flash clears low bumpers and wheels.
        if (hitPoint.HasValue) return hitPoint.Value + Vector3.up * .25f;

        Camera camera = Camera.main;
        Vector3 source = attacker != null ? attacker.transform.position
            : camera != null ? camera.transform.position : transform.position + transform.right * 4f;
        Collider hull = GetComponent<Collider>();
        if (hull != null)
            return hull.ClosestPoint(source) + Vector3.up * .2f;

        return transform.position + (source - transform.position).normalized * 1.2f + Vector3.up * .8f;
    }

    private float GetSpeedTowardEnemyKmh(HordeEnemy enemy)
    {
        Vector3 toEnemy = enemy.transform.position -
                          carRigidbody.worldCenterOfMass;

        toEnemy = Vector3.ProjectOnPlane(toEnemy, Vector3.up);

        // Use the car's movement direction if the enemy is
        // almost directly at the car's centre.
        if (toEnemy.sqrMagnitude < 0.001f)
        {
            toEnemy = Vector3.ProjectOnPlane(
                velocityBeforePhysicsStep,
                Vector3.up
            );

            if (toEnemy.sqrMagnitude < 0.001f)
            {
                toEnemy = Vector3.ProjectOnPlane(
                    transform.forward,
                    Vector3.up
                );
            }
        }

        toEnemy.Normalize();

        Vector3 horizontalVelocity = Vector3.ProjectOnPlane(
            velocityBeforePhysicsStep,
            Vector3.up
        );

        return Vector3.Dot(horizontalVelocity, toEnemy) * 3.6f;
    }

    private void OnEnable()
    {
        if (carStats != null)
            carStats.MaxVehicleHealthChanged += OnMaxVehicleHealthChanged;
    }

    private void OnDisable()
    {
        airborneSeconds = 0f;
        if (tireTrails != null) tireTrails.BreakTracks();
        EndSkidSegment(ref rearLeftSkidSegment);
        EndSkidSegment(ref rearRightSkidSegment);

        if (fireTrail != null)
            fireTrail.ClearTrail();

        if (carStats != null)
            carStats.MaxVehicleHealthChanged -= OnMaxVehicleHealthChanged;
    }

    private void OnDestroy()
    {
        if (tireTrails != null) Destroy(tireTrails.gameObject);
    }

    private void OnMaxVehicleHealthChanged(float oldMax, float newMax)
    {
        if (applyingDeathTarot) return;
        // Ignore changes before Start initializes the vehicle's health.
        if (!vehicleHealthInitialized)
            return;

        if (newMax > oldMax && RestoreVehicleHealth(newMax - oldMax, share: false) > 0f)
            return;

        currentVehicleHealth = Mathf.Min(currentVehicleHealth, newMax);

        if (currentVehicleHealth <= 0f && !vehicleWrecked)
            OnVehicleHealthDepleted();

        VehicleHealthChanged?.Invoke(currentVehicleHealth, newMax);
    }
}
