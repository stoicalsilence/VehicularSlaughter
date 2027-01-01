using System.Collections.Generic;
using UnityEngine;

/// <summary>Places the existing, Inspector-wired scene actors when TerrainGenerator starts a run.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TerrainGenerator))]
[DefaultExecutionOrder(-1000)] // Select before HUD subscriptions and vehicle Awake calls.
public sealed class RunStartSpawn : MonoBehaviour
{
    [System.Serializable]
    private struct VehicleOption
    {
        public LoadoutItem item;
        public CarController controller;
    }

    [Tooltip("The on-foot player instance in this scene.")]
    [SerializeField] private PlayerVehicleInteractor player;
    [Tooltip("Match the menu items to scene vehicles. The first owned entry is the default for direct play.")]
    [SerializeField] private VehicleOption[] vehicles;
    [SerializeField] private HordeManager horde;
    [SerializeField] private CarHealthMeter healthMeter;
    [SerializeField] private CarBatteryMeter batteryMeter;
    [SerializeField] private SpeedometerMeter speedometer;
    [Tooltip("HUD visuals outside the meter controllers to hide for vehicle-free runs.")]
    [SerializeField] private GameObject[] vehicleHud = new GameObject[0];
    private CarController car;

    [Header("Placement")]
    [Tooltip("Horizontal distance from the middle of the four wheels to the player, on the car's left.")]
    [SerializeField, Min(1f)] private float playerDistance = 4f;
    [Tooltip("Degrees the player looks left of the car at spawn. Zero centres the car.")]
    [SerializeField, Range(0f, 50f)] private float openingViewAngle = 32f;
    [Tooltip("Keep this radius around the pair clear of scenery and map edges. Increase it for larger vehicles or decorative props without colliders.")]
    [SerializeField, Min(1f)] private float clearanceRadius = 6f;
    [Tooltip("Maximum ground angle at the player, car centre and each wheel, in degrees.")]
    [SerializeField, Range(0f, 35f)] private float maxSlope = 12f;
    [Tooltip("Number of candidate locations to try before reporting a placement error.")]
    [SerializeField, Min(1)] private int attempts = 200;

    private void Awake()
    {
        if (RunChallenge.OnFoot)
        {
            foreach (var option in vehicles)
                if (option.controller != null) option.controller.gameObject.SetActive(false);
            player.SetStartingVehicle(null, null);
            if (horde != null) horde.SetRunVehicle(null);
            if (healthMeter != null) healthMeter.gameObject.SetActive(false);
            if (batteryMeter != null) batteryMeter.gameObject.SetActive(false);
            foreach (var visual in vehicleHud)
                if (visual != null) visual.SetActive(false);
            return;
        }

        foreach (var option in vehicles)
        {
            if (option.controller == null || option.item == null ||
                option.item.slot != LoadoutSlot.Vehicle || !option.item.Owned) continue;

            if (car == null) car = option.controller;
            if (option.item != RunLoadout.Vehicle) continue;
            car = option.controller;
            break;
        }

        foreach (var option in vehicles)
            if (option.controller != null && option.controller != car)
                option.controller.gameObject.SetActive(false);

        if (car == null || player == null)
        {
            Debug.LogError("RunStartSpawn needs a player and an owned starting vehicle.", this);
            return;
        }

        var stats = car.GetComponent<CarStats>();
        if (car.VehicleTurret != null && player.TryGetComponent(out PlayerGun gun))
            car.VehicleTurret.BindStartingWeapon(gun);
        player.SetStartingVehicle(car, stats);
        if (horde != null) horde.SetRunVehicle(car);
        if (healthMeter != null)
        {
            healthMeter.car = car;
            healthMeter.carStats = stats;
        }
        if (batteryMeter != null) batteryMeter.car = car;
        if (speedometer != null) speedometer.SetStartingVehicle(car);
        car.gameObject.SetActive(true);
    }

    internal void Place(TerrainGenerator map, IReadOnlyList<Vector3> scenery)
    {
        if (player == null || !player.isActiveAndEnabled || (!RunChallenge.OnFoot && (car == null || !car.isActiveAndEnabled)))
        {
            Debug.LogError("RunStartSpawn needs the active scene player and car assigned in the Inspector.", this);
            return;
        }

        Camera view = player.ActiveViewCamera;
        CharacterController capsule = player.GetComponent<CharacterController>();
        if (capsule == null || !capsule.enabled || view == null || !view.isActiveAndEnabled ||
            !view.transform.IsChildOf(player.transform) || player.IsInVehicle)
        {
            Debug.LogError("RunStartSpawn needs an on-foot player with an enabled CharacterController and first-person camera under the player root.", player);
            return;
        }
        Terrain terrain = map.terrain;
        TerrainCollider ground = terrain != null ? terrain.GetComponent<TerrainCollider>() : null;
        if (ground == null || !ground.enabled || !ground.gameObject.activeInHierarchy ||
            terrain.terrainData == null || ground.terrainData != terrain.terrainData)
        {
            Debug.LogError("RunStartSpawn needs an active TerrainCollider using the generator's TerrainData.", this);
            return;
        }

        if (RunChallenge.OnFoot)
        {
            Physics.SyncTransforms();
            var rng = new System.Random(unchecked(map.seed ^ 0x31C5A21B));
            var hits = new Collider[32];
            for (int i = 0; i < attempts; i++)
            {
                Vector3 p = terrain.transform.position + Vector3.Scale(terrain.terrainData.size,
                    new Vector3((float)rng.NextDouble(), 0, (float)rng.NextDouble()));
                if (!map.IsInsidePlayableArea(p, clearanceRadius) ||
                    !TryGround(ground, p, capsule.slopeLimit, out RaycastHit foot) ||
                    !IsClear(foot.point, clearanceRadius, scenery, ground, hits)) continue;
                PlacePlayer(capsule, view, foot.point, Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0));
                return;
            }
            Debug.LogError($"No clear on-foot spawn for seed {map.seed}.", this);
            return;
        }

        VehicleSeat seat = car.GetComponent<VehicleSeat>();
        Rigidbody body = car.GetComponent<Rigidbody>();
        if (body == null || body.isKinematic || seat == null || !seat.isActiveAndEnabled ||
            !seat.CanBeEnteredByPlayer || seat.CarController != car)
        {
            Debug.LogError("RunStartSpawn needs a dynamic Rigidbody and an available VehicleSeat wired to this car, its driver seat and exit point.", car);
            return;
        }

        // Capture rest tyre contact points in world units relative to the authored pivot.
        WheelCollider[] wheels = { car.frontLeftCollider, car.frontRightCollider, car.rearLeftCollider, car.rearRightCollider };
        Vector3[] tyres = new Vector3[wheels.Length];
        Vector3 wheelCentre = Vector3.zero;
        for (int i = 0; i < wheels.Length; i++)
        {
            WheelCollider wheel = wheels[i];
            if (wheel == null || !wheel.enabled || !wheel.gameObject.activeInHierarchy || wheel.attachedRigidbody != body)
            {
                Debug.LogError("Assign all four active WheelColliders on CarController under the car's Rigidbody.", car);
                return;
            }
            float extension = wheel.suspensionDistance * (1f - wheel.suspensionSpring.targetPosition);
            Vector3 contact = wheel.transform.TransformPoint(wheel.center - Vector3.up * (wheel.radius + extension));
            tyres[i] = Quaternion.Inverse(car.transform.rotation) * (contact - car.transform.position);
            wheelCentre += tyres[i];
        }
        wheelCentre /= tyres.Length;

        Physics.SyncTransforms();
        float playerRadius = Mathf.Max(capsule.bounds.extents.x, capsule.bounds.extents.z);
        float distance = playerDistance;
        float radius = clearanceRadius;
        foreach (Vector3 tyre in tyres)
        {
            Vector3 offset = tyre - wheelCentre;
            distance = Mathf.Max(distance, -offset.x + playerRadius + 0.75f);
            radius = Mathf.Max(radius, new Vector2(offset.x, offset.z).magnitude + 0.75f);
        }
        radius = Mathf.Max(radius, distance + playerRadius);
        Vector3 origin = terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        var random = new System.Random(unchecked(map.seed ^ 0x31C5A21B));
        var blockers = new Collider[32];
        float slopeLimit = Mathf.Min(maxSlope, capsule.slopeLimit);

        for (int i = 0; i < attempts; i++)
        {
            Vector3 point = origin + new Vector3((float)random.NextDouble() * size.x, 0f, (float)random.NextDouble() * size.z);
            Quaternion yaw = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
            if (!map.IsInsidePlayableArea(point, radius) ||
                !TryGround(ground, point, slopeLimit, out RaycastHit centre) ||
                !IsClear(centre.point, radius, scenery, ground, blockers))
                continue;

            if (!TryGround(ground, centre.point - yaw * Vector3.right * distance, slopeLimit, out RaycastHit feet))
                continue;

            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, centre.normal) * yaw;
            Vector3 carPosition = centre.point - rotation * wheelCentre;
            if (!FitWheels(ground, tyres, rotation, slopeLimit, ref carPosition))
                continue;

            // Both poses are valid before either actor moves. Keep every component and subscription alive.
            body.position = carPosition;
            body.rotation = rotation;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            car.ParkForRunStart();

            Camera carCamera = seat.VehicleCamera;
            if (carCamera != null && !carCamera.transform.IsChildOf(car.transform))
                carCamera.transform.position = carPosition + rotation * new Vector3(0f, 2f, -5f);

            Vector3 towardCar = Vector3.ProjectOnPlane(centre.point - feet.point, Vector3.up);
            Quaternion facing = Quaternion.AngleAxis(-openingViewAngle, Vector3.up) * Quaternion.LookRotation(towardCar);
            PlacePlayer(capsule, view, feet.point, facing);
            return;
        }

        Debug.LogError($"RunStartSpawn could not find a clear start for seed {map.seed} in {attempts} attempts. Check Clearance Radius, Max Slope, and scenery density on this map.", this);
    }

    private void PlacePlayer(CharacterController capsule, Camera view, Vector3 feet, Quaternion facing)
    {
        Vector3 position = feet + Vector3.up * (capsule.bounds.extents.y + 0.02f)
            - facing * Vector3.Scale(capsule.center, player.transform.lossyScale);
        capsule.enabled = false;
        player.transform.SetPositionAndRotation(position, facing);
        capsule.enabled = true;
        view.transform.rotation = facing;
        Physics.SyncTransforms();
    }

    private static bool TryGround(TerrainCollider ground, Vector3 point, float slopeLimit, out RaycastHit hit)
    {
        // Query this collider directly so holes are rejected and a roof can never count as ground.
        point.y = ground.transform.position.y + ground.terrainData.size.y + 1f;
        return ground.Raycast(new Ray(point, Vector3.down), out hit, ground.terrainData.size.y + 2f)
            && Vector3.Angle(hit.normal, Vector3.up) <= slopeLimit;
    }

    private bool IsClear(Vector3 centre, float radius, IReadOnlyList<Vector3> scenery, TerrainCollider ground, Collider[] blockers)
    {
        foreach (Vector3 prop in scenery)
        {
            Vector3 offset = prop - centre;
            if (offset.x * offset.x + offset.z * offset.z < radius * radius)
                return false;
        }

        int count = Physics.OverlapSphereNonAlloc(centre, radius, blockers, ~0, QueryTriggerInteraction.Ignore);
        if (count == blockers.Length) return false;
        for (int i = 0; i < count; i++)
        {
            Collider blocker = blockers[i];
            if (blocker != ground && !blocker.transform.IsChildOf(player.transform) && (car == null || !blocker.transform.IsChildOf(car.transform)))
                return false;
        }
        return true;
    }

    private static bool FitWheels(TerrainCollider ground, Vector3[] tyres, Quaternion rotation, float slopeLimit, ref Vector3 position)
    {
        float lift = float.NegativeInfinity;
        foreach (Vector3 tyre in tyres)
        {
            Vector3 contact = position + rotation * tyre;
            if (!TryGround(ground, contact, slopeLimit, out RaycastHit hit)) return false;
            lift = Mathf.Max(lift, hit.point.y - contact.y);
        }
        position.y += lift + 0.02f;
        return true;
    }
}
