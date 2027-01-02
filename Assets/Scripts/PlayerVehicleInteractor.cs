using System.Collections.Generic;
using Q3Movement;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Finds a nearby VehicleSeat and switches between the Q3 first-person controller and vehicle
/// controls/camera. Attach this to the same root GameObject as Q3PlayerController and its
/// CharacterController.
/// </summary>
// Resolve a mark after the orbit camera moves and before the turret poses its indicator.
[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
public sealed class PlayerVehicleInteractor : MonoBehaviour
{
    [Header("Player References")]
    [SerializeField] private Q3PlayerController playerController;
    [SerializeField] private CharacterController characterController;
    [Tooltip("The player's first-person camera, not the vehicle camera.")]
    [SerializeField] private Camera playerCamera;
    [Tooltip("Optional AudioListener on the first-person camera. Auto-detected if left empty.")]
    [SerializeField] private AudioListener playerAudioListener;

    [Header("Interaction")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;
    [SerializeField, Min(0.25f)] private float interactionRadius = 3f;
    [Tooltip("Only colliders on these layers are considered for vehicle detection.")]
    [SerializeField] private LayerMask vehicleLayers = ~0;
    [Tooltip("Prevent exiting while the vehicle is moving faster than this speed, in km/h.")]
    [SerializeField] private GameObject enterPrompt;
    [Tooltip("Optional UI object shown while inside a vehicle. The prompt can explain the exit key.")]
    [SerializeField] private GameObject exitPrompt;

    [Header("Turret Target Marking")]
    [Tooltip("Initial car turret for marking on foot, before entering a vehicle.")]
    [SerializeField] private TurretGun markingTurret;
    [SerializeField] private KeyCode markTargetKey = KeyCode.Q;
    [Tooltip("Additional marking input available only while driving. None disables it.")]
    [SerializeField] private KeyCode vehicleMarkTargetKey = KeyCode.Mouse0;
    [SerializeField, Min(1f)] private float markTargetDistance = 200f;
    [Tooltip("Include enemy hitboxes and solid world geometry. Exclude non-blocking effects.")]
    [SerializeField] private LayerMask markTargetLayers = ~0;

    [Header("Vehicle Turret Controls")]
    [Tooltip("Manually reload the occupied vehicle's turret. None disables it.")]
    [SerializeField] private KeyCode turretReloadKey = KeyCode.R;

    [Header("Easy Target Marking (On Foot + In Car)")]
    [Tooltip("Use the marking input to mark a visible enemy near the screen centre, both on foot and in a car. Disable for exact crosshair marking.")]
    [FormerlySerializedAs("easyMarkingInCar")]
    [SerializeField] private bool easyTargetMarking = true;
    [Tooltip("When enabled, EMP and Elite enemies receive a modest aim-assist advantage. Any direct crosshair hit always wins.")]
    [SerializeField] private bool prioritizeSpecialTargets = true;
    [Tooltip("Reduces the aim-assist score for Elite enemies. 0.15 = 15% advantage.")]
    [SerializeField, Range(0f, 0.5f)] private float eliteMarkingBias = 0.15f;
    [Tooltip("Reduces the aim-assist score for EMP enemies. 0.25 = 25% advantage.")]
    [SerializeField, Range(0f, 0.5f)] private float empMarkingBias = 0.25f;
    [Tooltip("Performance option: set to enemy collider layers only. The line-of-sight raycasts still use Mark Target Layers so walls block marks.")]
    [SerializeField] private LayerMask markCandidateLayers = ~0;
    [Tooltip("Maximum miss distance from a visible hitbox as a fraction of screen height.")]
    [SerializeField, Range(.01f, .25f)] private float footMarkRadius = .065f;
    [Tooltip("Extra leeway for the chase camera, which has no crosshair.")]
    [SerializeField, Range(.01f, .25f)] private float drivingMarkRadius = .11f;
    [SerializeField, Range(1f, 2f)] private float gamepadMarkRadiusMultiplier = 1.35f;

    [Tooltip("Hold for this many seconds to preview before releasing to mark.")]
    [SerializeField, Range(.08f, .5f)] private float markPreviewDelay = .16f;

    private Collider[] easyMarkCandidates = new Collider[256];
    private TurretGun lastDrivenTurret;
    private bool markHeld, sampledMark;
    private float markPressedAt, nextMarkAssist;
    private Transform pendingMark;
    private HordeEnemy pendingEnemy;
    private uint pendingGeneration;
    private readonly List<SpriteRenderer> previewBadges = new List<SpriteRenderer>(2);
    private RaycastHit[] markHitBuffer = new RaycastHit[32];

    private readonly Collider[] overlapBuffer = new Collider[64];
    private VehicleSeat nearbyVehicle;
    private VehicleSeat currentVehicle;
    public CarController currentCarController;
    private Transform previousParent;
    private readonly List<Renderer> hiddenViewmodels = new List<Renderer>();

    private bool previousPlayerControllerEnabled;
    private bool previousCharacterControllerEnabled;
    private bool previousPlayerCameraEnabled;
    private bool previousPlayerAudioListenerEnabled;

    public GameObject crosshair;

    public AudioClip enterVehicleSound;
    public AudioClip exitVehicleSound;

    public bool IsInVehicle => currentVehicle != null;

    // The active gameplay view, independent of camera tags and driving input.
    public Camera ActiveViewCamera => currentVehicle != null
        ? currentVehicle.VehicleCamera
        : playerCamera;

    internal void SetStartingVehicle(CarController car, CarStats stats)
    {
        markingTurret = car != null ? car.VehicleTurret : null;
        if (TryGetComponent(out PlayerRadio radio)) radio.carController = car;
        if (TryGetComponent(out PlayerInventory inventory)) inventory.SetCurrentCarStats(stats);
    }

    private void Awake()
    {
        GameInput.RegisterLegacyDefault(GameAction.EnterExitVehicle, interactKey);
        GameInput.RegisterLegacyDefault(GameAction.MarkTarget, markTargetKey);
        GameInput.RegisterLegacyDefault(GameAction.VehicleMark, vehicleMarkTargetKey);
        GameInput.RegisterLegacyDefault(GameAction.TurretReload, turretReloadKey);
        if (playerController == null)
            playerController = GetComponent<Q3PlayerController>();

        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>(true);

        if (playerAudioListener == null && playerCamera != null)
            playerAudioListener = playerCamera.GetComponent<AudioListener>();

        if (playerController == null)
            Debug.LogError("PlayerVehicleInteractor: Assign a Q3PlayerController on the player root.", this);

        if (characterController == null)
            Debug.LogError("PlayerVehicleInteractor: A CharacterController is required on the player root.", this);

        if (playerCamera == null)
            Debug.LogError("PlayerVehicleInteractor: Assign the player's first-person Camera.", this);

        SetPromptActive(enterPrompt, false);
        SetPromptActive(exitPrompt, false);
    }

    private void Update()
    {
        if (PauseMenu.GameIsPaused || RunDeathSequence.Active) return;
        // Capture once regardless of whether Q3 movement is enabled.
        RefreshInputPrompts();
        if (!markHeld && Time.timeScale > 0f && GameInput.Down(IsInVehicle ? GameAction.VehicleMark : GameAction.MarkTarget))
        {
            markHeld = true;
            markPressedAt = Time.unscaledTime;
        }

        if (currentVehicle != null)
        {
            // Defensive fallback if the car's immediate ejection did not reach this occupant.
            if (currentCarController != null && currentCarController.IsVehicleWrecked)
            {
                currentCarController.EjectOccupant(this);
                return;
            }

            nearbyVehicle = null;
            SetPromptActive(enterPrompt, false);
            SetPromptActive(exitPrompt, true);

            if (GameInput.Down(GameAction.EnterExitVehicle))
            {
                ExitVehicle();
                return;
            }

            if (Time.timeScale > 0f)
            {
                if (GameInput.Down(GameAction.TurretReload) &&
                    currentCarController != null)
                {
                    TurretGun turret = currentCarController.VehicleTurret;
                    if (turret != null)
                        turret.Reload();
                }
            }

            return;
        }

        nearbyVehicle = FindNearbyVehicle();
        SetPromptActive(enterPrompt, nearbyVehicle != null);
        SetPromptActive(exitPrompt, false);

        if (nearbyVehicle != null && GameInput.Down(GameAction.EnterExitVehicle))
            EnterVehicle(nearbyVehicle);
    }

    private int promptBindingVersion = -1;
    private void RefreshInputPrompts()
    {
        if (promptBindingVersion == GameInput.Version) return;
        promptBindingVersion = GameInput.Version;
        SetInputPrompt(enterPrompt, "Enter vehicle");
        SetInputPrompt(exitPrompt, "Exit vehicle");
    }
    private static void SetInputPrompt(GameObject prompt, string caption)
    {
        TMP_Text text = prompt != null ? prompt.GetComponentInChildren<TMP_Text>(true) : null;
        if (text != null) text.text = caption + " [" + GameInput.Display(GameAction.EnterExitVehicle) + "]";
    }

    private void LateUpdate()
    {
        if (!markHeld) return;
        GameAction action = IsInVehicle ? GameAction.VehicleMark : GameAction.MarkTarget;
        bool held = GameInput.Held(action);
        UpdateMarkInput(held, !held && GameInput.Up(action));
    }

    private void UpdateMarkInput(bool held, bool released)
    {
        Camera view = ActiveViewCamera;
        TurretGun turret = IsInVehicle
            ? (currentCarController != null && !currentCarController.IsVehicleWrecked ? currentCarController.VehicleTurret : null)
            : (lastDrivenTurret != null ? lastDrivenTurret : markingTurret);
        if (Time.timeScale <= 0f || PauseMenu.GameIsPaused || RunDeathSequence.Active ||
            (!IsInVehicle && (playerController == null || !playerController.isActiveAndEnabled)) ||
            view == null || !view.isActiveAndEnabled || turret == null ||
            !turret.CanOperate || turret.IsEmpDisabled || !turret.isActiveAndEnabled || (!held && !released))
        {
            CancelMark();
            return;
        }

        // Capture at press for a quick tap. After the threshold, commit exactly
        // the last ghost shown, even if the stick moves as its button comes up.
        bool preview = Time.unscaledTime - markPressedAt >= markPreviewDelay;
        if (!sampledMark || (preview && !released))
        {
            Ray aim = view.ViewportPointToRay(new Vector3(.5f, .5f));
            Transform carRoot = IsInVehicle ? currentCarController.transform : null;
            Transform target = FirstMarkHit(aim, markTargetDistance, carRoot);
            if (target == null && easyTargetMarking)
            {
                // Direct hits update every frame. Limit expensive crowd searches while held.
                if (Time.unscaledTime >= nextMarkAssist)
                {
                    target = FindEasyMarkTarget(view, aim, carRoot);
                    nextMarkAssist = Time.unscaledTime + 1f / 30f;
                }
                else if (MarkCandidateValid()) target = pendingMark;
            }
            else nextMarkAssist = 0f;

            sampledMark = true;
            if (target != pendingMark || !MarkCandidateValid())
            {
                pendingMark = target;
                pendingEnemy = target != null ? target.GetComponent<HordeEnemy>() : null;
                if (pendingEnemy != null)
                {
                    pendingGeneration = pendingEnemy.SpawnGeneration;
                    pendingEnemy.GetComponentsInChildren(true, previewBadges);
                }
            }
        }

        if (released)
        {
            if (MarkCandidateValid()) turret.MarkTarget(pendingMark);
            CancelMark();
        }
        else if (preview && MarkCandidateValid())
            turret.DrawMarkPreview(view, pendingMark, pendingEnemy, previewBadges);
    }

    private bool MarkCandidateValid()
    {
        return pendingMark != null && pendingMark.gameObject.activeInHierarchy &&
            (pendingEnemy == null || (pendingEnemy.SpawnGeneration == pendingGeneration &&
             pendingEnemy.isActiveAndEnabled && !pendingEnemy.IsDead));
    }

    private void CancelMark()
    {
        markHeld = sampledMark = false;
        pendingMark = null;
        pendingEnemy = null;
        previewBadges.Clear();
        nextMarkAssist = 0f;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) CancelMark();
    }

    // Direct hits and assisted samples obey the same cover, vehicle and crystal rules.
    private Transform FirstMarkHit(Ray ray, float distance, Transform occupiedCarRoot)
    {
        // RaycastNonAlloc results are unordered. Find the nearest non-self hit.
        // A full buffer is not guaranteed to contain the nearest hit, so grow
        // the buffer on saturation and reuse it for subsequent preview frames.
        var triggers = XPCrystal.HasActive ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore;
        int count;
        while ((count = Physics.RaycastNonAlloc(ray, markHitBuffer, distance, markTargetLayers, triggers)) == markHitBuffer.Length)
            System.Array.Resize(ref markHitBuffer, markHitBuffer.Length * 2);
        RaycastHit[] hits = markHitBuffer;

        Collider closest = null;
        float closestDistance = float.PositiveInfinity;

        for (int i = 0; i < count; i++)
        {
            Collider candidate = hits[i].collider;
            if (candidate == null || (candidate.isTrigger && XPCrystal.FromHit(candidate) == null) || hits[i].distance >= closestDistance)
                continue;

            Transform hitTransform = candidate.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;

            // The third-person camera may look through the occupied car.
            // Ignore its own body, but keep all other solid geometry blocking.
            if (occupiedCarRoot != null &&
                (hitTransform == occupiedCarRoot || hitTransform.IsChildOf(occupiedCarRoot)))
                continue;

            closest = candidate;
            closestDistance = hits[i].distance;
        }

        if (closest == null)
            return null;

        return ResolveMarkTarget(closest);
    }

    // Only after a direct miss. Bound the search to a box enclosing the assist cone.
    private Transform FindEasyMarkTarget(Camera camera, Ray aim, Transform carRoot)
    {
        float radius = carRoot != null ? drivingMarkRadius : footMarkRadius;
        if (GamepadInput.Active) radius *= gamepadMarkRadiusMultiplier;
        float reach = markTargetDistance;
        float halfWidth = 2f * radius * (camera.orthographic ? camera.orthographicSize :
            reach * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f));
        Vector3 halfSize = new Vector3(halfWidth, halfWidth, reach * .5f);
        Vector3 center = aim.GetPoint(halfSize.z);
        var triggers = XPCrystal.HasActive ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore;
        int count;
        while ((count = Physics.OverlapBoxNonAlloc(center, halfSize, easyMarkCandidates,
                   camera.transform.rotation, markCandidateLayers & markTargetLayers, triggers)) == easyMarkCandidates.Length)
            System.Array.Resize(ref easyMarkCandidates, easyMarkCandidates.Length * 2);

        Transform best = null;
        float bestScore = float.PositiveInfinity;
        Vector3 eye = camera.transform.position;
        for (int i = 0; i < count; ++i)
        {
            Collider col = easyMarkCandidates[i];
            if (col == null || (col.isTrigger && XPCrystal.FromHit(col) == null)) continue;
            Transform target = ResolveMarkTarget(col);
            if (target == null) continue;

            Bounds bounds = col.bounds;
            float depth = Vector3.Dot(bounds.center - aim.origin, aim.direction);
            if (depth <= 0f) continue;
            float bias = GetMarkScoreMultiplier(target.GetComponent<HordeEnemy>());

            // Aim near a shoulder or a head even when the centre is far away.
            // ClosestPoint is only supported for primitives and convex meshes.
            Vector3 axisPoint = aim.GetPoint(depth);
            Vector3 edge = col is MeshCollider mesh && !mesh.convex
                ? bounds.ClosestPoint(axisPoint) : col.ClosestPoint(axisPoint);
            Vector3 inset = Vector3.Lerp(edge, bounds.center, .04f);
            if (TrySample(inset)) continue;
            if (TrySample(bounds.center)) continue;

            // The body may be hidden by a shorter bot, terrain or the edge of a prop.
            // Keep the probes near the aim ray even on a large, close enemy.
            float spread = halfWidth * (camera.orthographic ? 1f : depth / reach);
            Vector3 lift = Vector3.up * (Mathf.Min(bounds.extents.y, spread) * .78f);
            TrySample(inset + lift);
            TrySample(inset - lift);

            bool TrySample(Vector3 point)
            {
                Vector3 screen = camera.WorldToViewportPoint(point);
                if (screen.z <= 0f) return false;
                float dx = (screen.x - .5f) * camera.aspect;
                float dy = screen.y - .5f;
                float miss = dx * dx + dy * dy;
                if (miss > radius * radius) return false;

                Vector3 delta = point - eye;
                float range = delta.magnitude;
                if (range < .001f || range > reach) return false;
                float score = miss * bias + .001f * radius * radius * (range / reach);
                if (score >= bestScore) return false;
                if (FirstMarkHit(new Ray(eye, delta), range + .05f, carRoot) != target) return false;
                best = target;
                bestScore = score;
                return true;
            }
        }
        return best;
    }

    private static Transform ResolveMarkTarget(Collider collider)
    {
        if (collider == null) return null;
        XPCrystal crystal = XPCrystal.FromHit(collider);
        if (crystal != null) return crystal.transform;
        var enemy = collider.GetComponentInParent<HordeEnemy>();
        if (enemy != null) return !enemy.IsDead && enemy.isActiveAndEnabled ? enemy.transform : null;
        var structure = collider.GetComponentInParent<DestructibleEnemyStructure>();
        return structure != null && structure.IsTargetable ? structure.transform : null;
    }

    private float GetMarkScoreMultiplier(HordeEnemy enemy)
    {
        if (!prioritizeSpecialTargets || enemy == null) return 1f;
        if (enemy.IsEMP) return 1f - Mathf.Clamp(empMarkingBias, 0f, 0.5f);
        if (enemy.IsElite) return 1f - Mathf.Clamp(eliteMarkingBias, 0f, 0.5f);
        return 1f;
    }

    private VehicleSeat FindNearbyVehicle()
    {
        Vector3 origin = transform.position;
        int count = Physics.OverlapSphereNonAlloc(
            origin,
            interactionRadius,
            overlapBuffer,
            vehicleLayers,
            QueryTriggerInteraction.Collide);

        VehicleSeat best = null;
        float bestDistanceSqr = float.PositiveInfinity;

        for (int i = 0; i < count; i++)
        {
            Collider candidateCollider = overlapBuffer[i];
            if (candidateCollider == null)
                continue;

            VehicleSeat seat = candidateCollider.GetComponentInParent<VehicleSeat>();
            if (seat == null || !seat.CanBeEnteredByPlayer)
                continue;

            CarController car = FindCarController(seat);
            if (car != null && car.IsVehicleWrecked)
                continue;

            Vector3 closestPoint = candidateCollider.ClosestPoint(origin);
            float distanceSqr = (closestPoint - origin).sqrMagnitude;
            if (distanceSqr < bestDistanceSqr)
            {
                bestDistanceSqr = distanceSqr;
                best = seat;
            }
        }

        return best;
    }

    private void HideFirstPersonModels()
    {
        // Keep the weapon and radio animators alive, including a paused reload.
        // Include inactive parts since switching away from the radio can reveal them.
        playerCamera.GetComponentsInChildren(true, hiddenViewmodels);
        for (int i = hiddenViewmodels.Count - 1; i >= 0; i--)
        {
            Renderer part = hiddenViewmodels[i];
            if (part.forceRenderingOff)
                hiddenViewmodels.RemoveAt(i);
            else
                part.forceRenderingOff = true;
        }
    }

    private void EnterVehicle(VehicleSeat seat)
    {
        if (seat == null)
            return;

        CarController car = FindCarController(seat);
        if (car != null && car.IsVehicleWrecked)
            return;

        if (!seat.TryOccupy())
            return;

        CancelMark();
        currentCarController = car;
        if (car != null && car.VehicleTurret != null)
            lastDrivenTurret = car.VehicleTurret;

        if (currentCarController == null)
        {
            Debug.LogError(
                "PlayerVehicleInteractor: The occupied vehicle has no CarController. " +
                "Player damage cannot be routed to its health.",
                seat
            );
        }

        AudioManager.Play2D(enterVehicleSound, 1);
        previousParent = transform.parent;
        previousPlayerControllerEnabled = playerController != null && playerController.enabled;
        previousCharacterControllerEnabled = characterController != null && characterController.enabled;
        previousPlayerCameraEnabled = playerCamera != null && playerCamera.enabled;
        previousPlayerAudioListenerEnabled = playerAudioListener != null && playerAudioListener.enabled;

        // Reset camera roll before disabling the player controller.
        if (playerController != null && playerCamera != null)
        {
            playerController.ResetMouseLookStrafeTilt(playerCamera.transform);
        }

        // Stop player movement/collision before teleporting the player root into the vehicle.
        if (playerController != null)
        {
            playerController.enabled = false;
            playerController.SendMessage(
                "ResetMovementState",
                SendMessageOptions.DontRequireReceiver
            );
        }

        if (characterController != null)
            characterController.enabled = false;

        transform.SetParent(seat.DriverSeat, true);
        transform.SetPositionAndRotation(seat.DriverSeat.position, seat.DriverSeat.rotation);

        if (playerCamera != null)
        {
            HideFirstPersonModels();
            playerCamera.enabled = false;
        }

        if (playerAudioListener != null)
            playerAudioListener.enabled = false;

        seat.SetVehicleCameraActive(true);
        currentVehicle = seat;
        // Pause immediately so the reload tween cannot finish later this frame.
        if (TryGetComponent(out PlayerGun gun)) gun.PauseVehicleReload();
        nearbyVehicle = null;

        if (crosshair != null) crosshair.SetActive(false);

        SetPromptActive(enterPrompt, false);
        SetPromptActive(exitPrompt, true);
    }

    public void ForceEjectFromVehicle(CarController car, Vector3 explosionCentre,
        float horizontalSpeed, float verticalSpeed)
    {
        if (car == null || currentVehicle == null || currentCarController != car)
            return;

        Transform exitPoint = currentVehicle.ExitPoint;
        Vector3 exitPosition = exitPoint != null ? exitPoint.position : transform.position;
        Vector3 outward = Vector3.ProjectOnPlane(exitPosition - explosionCentre, Vector3.up);
        if (outward.sqrMagnitude < 0.001f)
            outward = Vector3.ProjectOnPlane(car.transform.right, Vector3.up);
        if (outward.sqrMagnitude < 0.001f)
            outward = Vector3.right;
        outward.Normalize();

        Rigidbody carBody = car.GetComponent<Rigidbody>();
        Vector3 inheritedVelocity = carBody != null ? carBody.GetPointVelocity(exitPosition) : Vector3.zero;
        // Use horizontal momentum only; give an upward launch even if the car is falling.
        Vector3 launchVelocity = Vector3.ProjectOnPlane(inheritedVelocity, Vector3.up)
            + outward * Mathf.Max(0f, horizontalSpeed)
            + Vector3.up * Mathf.Max(0f, verticalSpeed);

        // ExitVehicle restores parenting, seat occupancy, cameras and movement first.
        ExitVehicle(true);
        if (playerController != null && playerController.enabled)
            playerController.Launch(launchVelocity);
    }

    private void ExitVehicle(bool forced = false)
    {
        if (currentVehicle == null)
            return;

        VehicleSeat vehicle = currentVehicle;
        Transform exitPoint = vehicle.ExitPoint;
        if (!forced && currentCarController != null)
            currentCarController.ParkOnDriverExit();

        // Do not carry a pending vehicle mark into the on-foot camera,
        // including when a wreck forcibly ejects the player before LateUpdate.
        CancelMark();
        currentVehicle = null;
        nearbyVehicle = null;
        currentCarController = null;

        AudioManager.Play2D(exitVehicleSound, 1);

        // Disable the vehicle camera first.
        vehicle.SetVehicleCameraActive(false);

        // Restore the player's original parent.
        transform.SetParent(previousParent, true);

        if (exitPoint != null)
        {
            // Use the ExitPoint's forward direction as the player's
            // desired facing direction after exiting.
            Vector3 exitForward = Vector3.ProjectOnPlane(
                exitPoint.forward,
                Vector3.up
            );

            // Fallback in case the ExitPoint has an invalid forward direction.
            if (exitForward.sqrMagnitude < 0.001f)
            {
                exitForward = Vector3.ProjectOnPlane(
                    vehicle.transform.forward,
                    Vector3.up
                );
            }

            Quaternion exitRotation = exitForward.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(exitForward.normalized, Vector3.up)
                : transform.rotation;

            transform.SetPositionAndRotation(
                exitPoint.position,
                exitRotation
            );
        }

        if (forced)
        {
            if (exitPoint == null)
            {
                Vector3 forward = Vector3.ProjectOnPlane(vehicle.transform.forward, Vector3.up);
                transform.rotation = forward.sqrMagnitude > 0.001f
                    ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
            }
            PlaceEjectedPlayerOutsideCar(vehicle);
            Physics.SyncTransforms();
        }

        vehicle.Release();

        // Restore the first-person camera.
        foreach (Renderer part in hiddenViewmodels)
            if (part != null) part.forceRenderingOff = false;
        hiddenViewmodels.Clear();

        if (playerCamera != null)
            playerCamera.enabled = previousPlayerCameraEnabled;

        if (playerAudioListener != null)
            playerAudioListener.enabled = previousPlayerAudioListenerEnabled;

        if (characterController != null)
            characterController.enabled = previousCharacterControllerEnabled;

        if (playerController != null)
        {
            playerController.SendMessage(
                "ResetMovementState",
                SendMessageOptions.DontRequireReceiver
            );

            // IMPORTANT:
            // Update MouseLook's cached rotation BEFORE enabling the controller.
            playerController.SyncMouseLookToCurrentRotation(
                playerCamera != null ? playerCamera.transform : null
            );

            playerController.enabled = previousPlayerControllerEnabled;
        }

        if (crosshair != null) crosshair.SetActive(true);

        SetPromptActive(enterPrompt, false);
        SetPromptActive(exitPrompt, false);
    }

    // Called while the CharacterController is still disabled. Prefer the configured
    // ExitPoint; if it is obstructed, try positions above the car's solid colliders.
    private void PlaceEjectedPlayerOutsideCar(VehicleSeat vehicle)
    {
        Physics.SyncTransforms();
        if (vehicle.ExitPoint != null && IsEjectionPositionClear(transform.position))
            return;

        Transform carRoot = currentCarController != null ? currentCarController.transform : vehicle.transform;
        float roof = carRoot.position.y;
        foreach (Collider col in carRoot.GetComponentsInChildren<Collider>())
        {
            if (col.enabled && !col.isTrigger && !col.transform.IsChildOf(transform))
                roof = Mathf.Max(roof, col.bounds.max.y);
        }

        float feetOffset = 0f;
        if (characterController != null)
        {
            float scaleY = Mathf.Abs(transform.lossyScale.y);
            feetOffset = (characterController.height * 0.5f - characterController.center.y) * scaleY;
        }

        Vector3 candidate = new Vector3(carRoot.position.x, roof + feetOffset + 0.25f, carRoot.position.z);
        Vector3 side = Vector3.ProjectOnPlane(carRoot.right, Vector3.up).normalized;
        if (side.sqrMagnitude < 0.001f) side = Vector3.right;
        for (int i = 0; i < 4; i++)
        {
            Vector3 raised = candidate + Vector3.up * i;
            if (IsEjectionPositionClear(raised)) { transform.position = raised; return; }
            if (IsEjectionPositionClear(raised + side * 2f)) { transform.position = raised + side * 2f; return; }
            if (IsEjectionPositionClear(raised - side * 2f)) { transform.position = raised - side * 2f; return; }
        }

        // No free nearby capsule was found (for example, a cramped tunnel).
        // Fall back to the roof rather than leaving the player attached to the wreck.
        transform.position = candidate;
        Debug.LogWarning("Vehicle ejection: no unobstructed exit position found.", this);
    }

    private bool IsEjectionPositionClear(Vector3 position)
    {
        if (characterController == null)
            return true;

        Vector3 scale = transform.lossyScale;
        float radius = characterController.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfHeight = Mathf.Max(radius, characterController.height * Mathf.Abs(scale.y) * 0.5f);
        float segment = Mathf.Max(0f, halfHeight - radius);
        Vector3 centre = position + transform.TransformVector(characterController.center);
        float queryRadius = Mathf.Max(0.01f, radius - characterController.skinWidth);
        foreach (Collider col in Physics.OverlapCapsule(centre - Vector3.up * segment,
            centre + Vector3.up * segment, queryRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (col.transform == transform || col.transform.IsChildOf(transform))
                continue;
            if (Physics.GetIgnoreLayerCollision(gameObject.layer, col.gameObject.layer))
                continue;
            if (Physics.GetIgnoreCollision(characterController, col))
                continue;
            return false;
        }
        return true;
    }

    private void OnDisable()
    {
        CancelMark();
        SetPromptActive(enterPrompt, false);
        SetPromptActive(exitPrompt, false);

        // Release a live seat when this component is disabled. During scene teardown
        // Unity is already deactivating the seat and cannot reparent its children.
        if (currentVehicle != null && currentVehicle.DriverSeat != null &&
            currentVehicle.DriverSeat.gameObject.activeInHierarchy)
            ExitVehicle();
    }

    private static void SetPromptActive(GameObject prompt, bool active)
    {
        if (prompt != null && prompt.activeSelf != active)
            prompt.SetActive(active);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, interactionRadius);
    }

    private static CarController FindCarController(VehicleSeat seat)
    {
        if (seat == null)
            return null;

        CarController car = seat.GetComponent<CarController>();

        if (car == null)
            car = seat.GetComponentInParent<CarController>();

        if (car == null)
            car = seat.GetComponentInChildren<CarController>(true);

        return car;
    }

    public bool TryDamageCurrentVehicle(
    float damage,
    HordeEnemy attacker = null)
    {
        if (currentCarController == null)
            return false;

        return currentCarController.TakeVehicleDamage(damage, attacker);
    }
}
