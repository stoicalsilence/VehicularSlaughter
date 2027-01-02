using UnityEngine;

namespace Q3Movement
{
    /// <summary>
    /// Quake III CPM-style movement with terrain-aware ground movement, ground probing,
    /// ground snapping, jump buffering, coyote time, and controlled steep-slope sliding.
    /// Requires a CharacterController and the existing MouseLook class.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Q3PlayerController : MonoBehaviour
    {
        public PlayerInventory playerInventory;
        public StatTradeSystem statTradeSys;

        [Header("Aiming")]
        [SerializeField] private Camera m_Camera;
        [SerializeField] private MouseLook m_MouseLook = new MouseLook();

        [Header("References")]
        public PlayerStats playerStats;

        [Header("Movement")]
        [Tooltip("Minimum fraction of target speed gained per second after ground friction. Set to zero for classic movement.")]
        [SerializeField, Min(0f)] private float m_MinGroundResponse = 2f;

        [Tooltip("Automatically jump again while the jump button remains held.")]
        [SerializeField] public bool m_AutoBunnyHop = false;

        [Tooltip("Minimum upward speed for explosive knockback (m/s). Keeps glancing hits clear of ground snap.")]
        [SerializeField, Min(0f)] private float m_MinBlastLift = 4.5f;

        [Header("Terrain Grounding")]
        [Tooltip("Include terrain and walkable ground layers. For best results, use only ground/terrain layers.")]
        [SerializeField] private LayerMask m_GroundMask = ~0;
        [Tooltip("How far below the feet the controller probes for terrain.")]
        [SerializeField, Min(0.05f)] private float m_GroundProbeDistance = 0.65f;
        [Tooltip("Maximum gap over which the player can snap down to walkable ground.")]
        [SerializeField, Min(0f)] private float m_GroundSnapDistance = 0.35f;
        [Tooltip("Sphere-cast radius as a fraction of the CharacterController radius.")]
        [SerializeField, Range(0.1f, 0.95f)] private float m_GroundProbeRadius = 0.8f;
        [Tooltip("Briefly prevents a ground probe from cancelling a jump immediately after take-off.")]
        [SerializeField, Min(0f)] private float m_JumpGroundLockTime = 0.12f;

        [Header("Moving Platforms / Roof Riding")]
        [SerializeField] private bool m_EnableMovingPlatforms = true;
        [Tooltip("Additional layers to probe for vehicle and opt-in moving platform colliders. Normal terrain grounding still uses Ground Mask.")]
        [SerializeField] private LayerMask m_MovingPlatformMask = ~0;
        [Tooltip("Automatically recognize a Rigidbody with CarController on its root. Other bodies require MovingPlatform.")]
        [SerializeField] private bool m_AutoDetectCars = true;
        [SerializeField, Range(0f, 85f)] private float m_MaxPlatformSlope = 50f;
        [Tooltip("Fraction of the support's point velocity inherited when jumping or walking off.")]
        [SerializeField, Range(0f, 1f)] private float m_PlatformMomentumInheritance = 1f;
        [Tooltip("Cap inherited velocity (m/s), not ordinary player movement. Zero disables the cap.")]
        [SerializeField, Min(0f)] private float m_MaxInheritedPlatformSpeed = 45f;
        [Tooltip("Minimum position discontinuity threshold; expected physical travel raises this threshold during fast movement or a long frame.")]
        [SerializeField, Min(0.5f)] private float m_PlatformTeleportDistance = 5f;
        [Tooltip("A blocked carry detaches instead of forcing the player through world geometry.")]
        [SerializeField, Min(0.05f)] private float m_PlatformBlockedTolerance = 0.3f;

        [Header("Jump Forgiveness")]
        [Tooltip("Time after leaving a walkable surface during which a jump can still be started.")]
        [SerializeField, Min(0f)] private float m_CoyoteTime = 0.08f;
        [Tooltip("A jump press is remembered this long while waiting to land.")]
        [SerializeField, Min(0f)] private float m_JumpBufferTime = 0.12f;

        [Header("Steep Slopes")]
        [Tooltip("Maximum speed while sliding on slopes steeper than CharacterController.slopeLimit.")]
        [SerializeField, Min(0f)] private float m_MaxSteepSlopeSpeed = 10f;
        [Tooltip("Fraction of normal ground speed available for steering on an unwalkable slope.")]
        [SerializeField, Range(0f, 1f)] private float m_SteepSlopeControl = 0.35f;

        [Header("Movement Audio")]
        [Tooltip("Optional dedicated AudioSource. If empty, one is created automatically.")]
        [SerializeField] private AudioSource m_MovementAudioSource;
        [Tooltip("Footstep clips selected at random. Fill this with one or more clips.")]
        [SerializeField] private AudioClip[] m_FootstepClips = new AudioClip[0];
        [Tooltip("Sound played whenever a jump is actually performed.")]
        [SerializeField] private AudioClip m_JumpClip;
        [Tooltip("Distance travelled along walkable ground between footstep sounds, in world units.")]
        [SerializeField, Min(0.1f)] private float m_FootstepDistance = 2.4f;
        [Tooltip("Minimum surface speed required to play footsteps.")]
        [SerializeField, Min(0f)] private float m_MinFootstepSpeed = 0.5f;
        [SerializeField, Range(0f, 1f)] private float m_FootstepVolume = 0.8f;
        [SerializeField, Range(0f, 1f)] private float m_JumpVolume = 0.8f;

        // Upgradeable movement values are owned by PlayerStats.
        public float friction => playerStats.friction;
        public float gravity => playerStats.gravity;
        public float jumpForce => playerStats.jumpForce;
        public float airControl => playerStats.airControl;

        public float groundMoveSpeed => playerStats.groundMoveSpeed;
        public float groundAcceleration => playerStats.groundAcceleration;
        public float groundDeceleration => playerStats.groundDeceleration;

        public float airMoveSpeed => playerStats.airMoveSpeed;
        public float airAcceleration => playerStats.airAcceleration;
        public float airDeceleration => playerStats.airDeceleration;

        public float strafeMaxSpeed => playerStats.strafeMaxSpeed;
        public float strafeAcceleration => playerStats.strafeAcceleration;
        public float strafeDeceleration => playerStats.strafeDeceleration;

        /// <summary>Magnitude of the CharacterController's measured velocity.</summary>
        public float Speed { get { return m_Character != null ? m_Character.velocity.magnitude : 0f; } }

        /// <summary>True when standing on a slope within CharacterController.slopeLimit.</summary>
        public bool IsGrounded { get { return m_IsGrounded; } }

        public event System.Action Jumped;
        // Downward speed on the last airborne move, before floor contact clips it.
        public event System.Action<float> Landed;
        private float m_LastAirborneFallSpeed;
        private float? m_AirbornePeak;
        internal bool IsAirborne => isActiveAndEnabled && m_Character != null && m_Character.enabled &&
            m_AirbornePeak.HasValue && !m_IsGrounded && !m_OnSteepSlope;

        private CharacterController m_Character;
        private readonly RaycastHit[] m_GroundHits = new RaycastHit[32];
        private Transform m_Tran;
        private Transform m_CamTran;

        // World-space velocity. On walkable ground it is kept tangent to the ground plane.
        private Vector3 m_PlayerVelocity = Vector3.zero;
        internal Vector3 WorldVelocity => m_PlayerVelocity;
        private Vector3 m_MoveDirectionNorm = Vector3.zero;
        private Vector3 m_MoveInput = Vector3.zero;
        private Vector3 m_GroundNormal = Vector3.up;

        private bool m_IsGrounded;
        private bool m_OnSteepSlope;
        private float m_GroundGap;
        private float m_JumpBufferTimer;
        private float m_TimeSinceGrounded = 999f;
        private float m_JumpGroundLockTimer;
        private float m_PlayerFriction;
        private float m_FootstepDistanceTravelled;
        private int m_LastFootstepClipIndex = -1;

        // The player remains unparented. Store the feet in the support body's
        // physics frame, not the rotating gun turret or the visual roof mesh.
        private Rigidbody m_PlatformBody;
        private MovingPlatform m_PlatformDriver;
        private Collider m_PlatformCollider;
        private Vector3 m_PlatformLocalFeet;
        private Vector3 m_PlatformLastPosition;
        private Quaternion m_PlatformLastRotation;
        private Vector3 m_PlatformPointVelocity;
        private Vector3 m_PlatformLastPlayerPosition;
        private float m_PlatformReattachTimer;
        public bool IsRidingMovingPlatform => m_PlatformBody != null;
        public Rigidbody RidingPlatform => m_PlatformBody;

        private void Start()
        {
            if (playerStats == null)
                playerStats = GetComponentInParent<PlayerStats>();

            if (playerStats == null)
            {
                Debug.LogError("Q3PlayerController: PlayerStats not found!", this);
                enabled = false;
                return;
            }

            m_Tran = transform;
            m_Character = GetComponent<CharacterController>();
            InitializeMovementAudio();

            if (m_Camera == null)
                m_Camera = Camera.main;

            if (m_Camera != null)
            {
                m_CamTran = m_Camera.transform;
                m_MouseLook.Init(m_Tran, m_CamTran);
                GameplayCameraOptions.Attach(m_Camera, false);
            }
        }

        private void Update()
        {
            if (Time.timeScale <= 0f)
                return;

            if (m_Character == null || !m_Character.enabled)
            {
                ClearPlatformState();
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            ReadMovementInput();

            m_MouseLook.UpdateCursorLock();
            if (m_CamTran != null)
                m_MouseLook.LookRotation(m_Tran, m_CamTran);

            UpdateJumpBuffer(dt);
            m_PlatformReattachTimer = Mathf.Max(0f, m_PlatformReattachTimer - dt);
            bool previouslyGrounded = m_IsGrounded;
            // Carry BEFORE probing the ground: otherwise the car may already have
            // moved out from under last frame's feet before we look for support.
            CarryWithPlatform(dt);
            if (!isActiveAndEnabled || !m_Character.enabled || Time.timeScale <= 0f)
                return;
            UpdateGrounding(dt);
            if (!previouslyGrounded && m_IsGrounded && m_LastAirborneFallSpeed > 0f)
            {
                Landed?.Invoke(m_LastAirborneFallSpeed);
                if (m_AirbornePeak.HasValue && playerInventory != null)
                {
                    Vector3 feet = m_Character.bounds.center - Vector3.up * m_Character.bounds.extents.y;
                    playerInventory.OnBootLanding(feet, m_AirbornePeak.Value - feet.y, m_PlayerVelocity);
                }
            }
            if (m_IsGrounded || m_OnSteepSlope) m_AirbornePeak = null;

            bool jumpRequested = m_AutoBunnyHop
                ? GameInput.Held(GameAction.Jump)
                : m_JumpBufferTimer > 0f;

            bool canJump = m_IsGrounded || m_TimeSinceGrounded <= m_CoyoteTime;
            bool jumpThisFrame = jumpRequested && canJump;

            if (m_IsGrounded)
            {
                // Avoid losing momentum on a buffered jump, as in classic bunny hopping.
                GroundMove(jumpRequested, dt);
            }
            else if (m_OnSteepSlope)
            {
                SteepSlopeMove(dt);
            }
            else
            {
                AirMove(dt);
            }

            if (jumpThisFrame)
                PerformJump();

            Vector3 displacement = m_PlayerVelocity * dt;

            // If descending over a small terrain dip, add a bounded downward correction.
            // Do not apply it during take-off; the jump lock also protects the next few frames.
            if (!jumpThisFrame && m_IsGrounded && (!m_Character.isGrounded || m_PlatformBody != null) &&
                m_JumpGroundLockTimer <= 0f && m_GroundGap > m_Character.skinWidth)
            {
                float snapAmount = Mathf.Min(
                    m_GroundGap - m_Character.skinWidth,
                    m_GroundSnapDistance);
                if (snapAmount > 0f)
                    displacement += Vector3.down * snapAmount;
            }

            // Maintain actual downward contact on a flat moving roof even when
            // standing still. This is not part of player velocity or jump momentum.
            if (!jumpThisFrame && m_IsGrounded && m_PlatformBody != null)
                displacement += Vector3.down * Mathf.Max(0.015f, m_Character.skinWidth * 0.25f);

            bool wasAirborne = !m_IsGrounded && !m_OnSteepSlope;
            if (wasAirborne)
            {
                float height = m_Character.bounds.min.y;
                m_AirbornePeak = Mathf.Max(m_AirbornePeak ?? height, height);
            }
            m_LastAirborneFallSpeed = wasAirborne ? Mathf.Max(0f, -m_PlayerVelocity.y) : 0f;
            CollisionFlags flags = m_Character.Move(displacement);
            if (!isActiveAndEnabled || !m_Character.enabled)
                return;

            // Only cancel vertical velocity for airborne ceiling/floor impacts. Ground movement
            // can legitimately have a vertical component while following a slope.
            if (wasAirborne && (flags & CollisionFlags.Above) != 0 && m_PlayerVelocity.y > 0f)
                m_PlayerVelocity.y = 0f;

            if (wasAirborne && (flags & CollisionFlags.Below) != 0 && m_PlayerVelocity.y < 0f)
                m_PlayerVelocity.y = 0f;

            if (playerInventory != null) playerInventory.OnFootMove(m_Character, m_CamTran, dt);
            UpdateFootstepSounds(dt);
            // Refresh the local anchor AFTER the player's own movement, so walking
            // along the roof does not get undone by the next frame's carry.
            FinishPlatformMove();
        }

        private void ReadMovementInput()
        {
            m_MoveInput = new Vector3(
                GameInput.Horizontal,
                0f,
                GameInput.Vertical);

            // Raw keyboard axes can have a magnitude of sqrt(2) diagonally. Clamp to prevent
            // diagonal movement from being faster than forward movement.
            if (m_MoveInput.sqrMagnitude > 1f)
                m_MoveInput.Normalize();
        }

        private void UpdateJumpBuffer(float dt)
        {
            if (GameInput.Down(GameAction.Jump))
                m_JumpBufferTimer = m_JumpBufferTime;
            else
                m_JumpBufferTimer = Mathf.Max(0f, m_JumpBufferTimer - dt);

            if (m_AutoBunnyHop && GameInput.Held(GameAction.Jump))
                m_JumpBufferTimer = m_JumpBufferTime;

            m_JumpGroundLockTimer = Mathf.Max(0f, m_JumpGroundLockTimer - dt);
        }

        /// <summary>
        /// Uses both CharacterController contact information and a terrain probe. The probe
        /// supplies a stable surface normal, which CharacterController.isGrounded alone lacks.
        /// </summary>
        private void UpdateGrounding(float dt)
        {
            // CharacterController.isGrounded can still describe the previous Move.
            // Do not let that stale contact or the ground probe cancel a fresh launch.
            if (m_JumpGroundLockTimer > 0f && m_PlayerVelocity.y > 0f)
            {
                m_IsGrounded = false;
                m_OnSteepSlope = false;
                m_GroundNormal = Vector3.up;
                m_GroundGap = float.PositiveInfinity;
                m_TimeSinceGrounded += dt;
                ClearPlatformState();
                return;
            }
            bool controllerGrounded = m_Character.isGrounded;
            RaycastHit hit;
            bool foundGround = ProbeGround(out hit);
            // A previous platform Move may report stale Below contact after
            // stepping off the roof. Require a fresh, nearby surface instead.
            bool hadPlatform = m_PlatformBody != null;
            if (hadPlatform) controllerGrounded = false;
            bool platformSupport = false;

            m_OnSteepSlope = false;
            m_GroundNormal = Vector3.up;
            m_GroundGap = float.PositiveInfinity;

            if (foundGround && hit.normal.y > 0.01f)
            {
                Bounds bounds = m_Character.bounds;
                Vector3 feetCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                float gap = Vector3.Dot(feetCenter - hit.point, hit.normal);

                // Ignore intersections that are too far away or indicate that the probe hit a
                // surface significantly above the controller's feet.
                float allowedPenetration = Mathf.Max(0.15f, m_Character.skinWidth * 2f);
                if (gap >= -allowedPenetration && gap <= m_GroundProbeDistance)
                {
                    m_GroundNormal = hit.normal.normalized;
                    m_GroundGap = Mathf.Max(0f, gap);

                    float slopeAngle = Vector3.Angle(m_GroundNormal, Vector3.up);
                    bool steepSurface = slopeAngle > m_Character.slopeLimit;
                    m_OnSteepSlope = steepSurface && m_JumpGroundLockTimer <= 0f;

                    // A steep face never becomes walkable merely because the take-off lock is
                    // active. The lock suppresses re-grounding, not the slope-limit rule itself.
                    if (steepSurface)
                    {
                        m_IsGrounded = false;
                    }
                    else
                    {
                        bool almostTouching = gap <= Mathf.Max(0.04f, m_Character.skinWidth * 1.5f);
                        bool descendingOrTouching = m_PlayerVelocity.y <= 0.05f || almostTouching;
                        bool probeCanGround = m_JumpGroundLockTimer <= 0f &&
                                              gap <= m_GroundSnapDistance &&
                                              descendingOrTouching;

                        m_IsGrounded = controllerGrounded || probeCanGround;
                        // Ground snapping can support a landing without Move reporting a hit.
                        if (m_IsGrounded && descendingOrTouching && gap <= m_GroundSnapDistance)
                            TryCollectCrate(hit.collider);
                        // A raised deck can catch a descending jump before the take-off
                        // lock expires. Require actual foot contact for that early landing.
                        if (m_IsGrounded && (m_JumpGroundLockTimer <= 0f || (controllerGrounded && almostTouching)) &&
                            m_PlatformReattachTimer <= 0f &&
                            slopeAngle <= Mathf.Min(m_MaxPlatformSlope, m_Character.slopeLimit) &&
                            gap <= Mathf.Max(m_GroundSnapDistance, m_Character.skinWidth * 1.5f))
                        {
                            platformSupport = TryAttachPlatform(hit.collider);
                            if (platformSupport) m_JumpGroundLockTimer = 0f;
                        }
                    }
                }
                else
                {
                    m_IsGrounded = controllerGrounded;
                }
            }
            else
            {
                // The controller contact is a useful fallback on steps and tight geometry where
                // a downward probe may miss the exact contact point.
                m_IsGrounded = controllerGrounded;
            }

            if (!platformSupport && hadPlatform)
            {
                // On an ordinary floor, don't add vehicle speed to ground movement.
                // On leaving an edge, transfer the point velocity exactly once.
                if (!m_IsGrounded) InheritPlatformVelocity();
                ClearPlatformState();
            }

            if (m_IsGrounded)
                m_TimeSinceGrounded = 0f;
            else
                m_TimeSinceGrounded += dt;
        }

        private bool ProbeGround(out RaycastHit hit)
        {
            Bounds bounds = m_Character.bounds;
            float radius = Mathf.Max(0.02f, m_Character.radius * m_GroundProbeRadius);
            Vector3 origin = bounds.center + Vector3.up * 0.05f;
            float castDistance = bounds.extents.y + m_GroundProbeDistance + 0.1f;

            // NonAlloc avoids a per-frame garbage allocation. Filter the player's own colliders
            // explicitly instead of excluding its whole layer (ground may share that layer).
            int probeMask = m_GroundMask.value;
            if (m_EnableMovingPlatforms) probeMask |= m_MovingPlatformMask.value;
            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                radius,
                Vector3.down,
                m_GroundHits,
                castDistance,
                probeMask,
                QueryTriggerInteraction.Ignore);

            hit = new RaycastHit();
            bool found = false;
            float nearestDistance = float.PositiveInfinity;
            // NonAlloc results are unordered, and a saturated buffer may omit
            // the actual support. Allocate only in this unusual case.
            RaycastHit[] hits = m_GroundHits;
            if (hitCount == m_GroundHits.Length && m_EnableMovingPlatforms)
            {
                hits = Physics.SphereCastAll(origin, radius, Vector3.down, castDistance,
                    probeMask, QueryTriggerInteraction.Ignore);
                hitCount = hits.Length;
            }

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = hits[i];
                if (candidate.collider == null ||
                    candidate.collider == m_Character ||
                    candidate.collider.transform == m_Tran ||
                    candidate.collider.transform.IsChildOf(m_Tran))
                {
                    continue;
                }

                // Extra platform layers must not turn arbitrary enemies, triggers,
                // scenery or other rigidbodies into new walkable ground.
                int layerBit = 1 << candidate.collider.gameObject.layer;
                bool normalGround = (m_GroundMask.value & layerBit) != 0;
                if (!normalGround && !TryResolvePlatform(candidate.collider, out _))
                    continue;
                if (candidate.distance < nearestDistance)
                {
                    nearestDistance = candidate.distance;
                    hit = candidate;
                    found = true;
                }
            }

            return found;
        }

        private Vector3 PlatformFeet()
        {
            Bounds bounds = m_Character.bounds;
            return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        private bool TryResolvePlatform(Collider col, out Rigidbody body)
        {
            body = null;
            if (!m_EnableMovingPlatforms || col == null || !col.enabled || col.isTrigger ||
                (m_MovingPlatformMask.value & (1 << col.gameObject.layer)) == 0 ||
                Physics.GetIgnoreLayerCollision(gameObject.layer, col.gameObject.layer) ||
                Physics.GetIgnoreCollision(m_Character, col)) return false;

            body = col.attachedRigidbody;
            if (body == null || !body.gameObject.activeInHierarchy ||
                body.transform == m_Tran || body.transform.IsChildOf(m_Tran) ||
                m_Tran.IsChildOf(body.transform)) return false;

            // CarController and the chassis Rigidbody share a GameObject in this project.
            CarController car = body.GetComponent<CarController>();
            if (car != null && (!car.isActiveAndEnabled || car.IsVehicleWrecked)) return false;
            MovingPlatform marker = body.GetComponent<MovingPlatform>();
            if (marker != null && !marker.isActiveAndEnabled) return false;
            return (m_AutoDetectCars && car != null) || marker != null;
        }

        private bool TryAttachPlatform(Collider col)
        {
            if (!TryResolvePlatform(col, out Rigidbody body)) return false;

            if (Vector3.Angle(body.rotation * Vector3.up, Vector3.up) > m_MaxPlatformSlope)
                return false;

            if (body != m_PlatformBody)
            {
                ClearPlatformState();
                m_PlatformBody = body;
                m_PlatformDriver = body.GetComponent<MovingPlatform>();
                // Forgiving landing: remove excessive world-space approach momentum
                // and settle onto the roof. Keep normal input-driven relative motion.
                Vector3 wish = Vector3.ProjectOnPlane(GetHorizontalWishDirection(), m_GroundNormal);
                float speed = Mathf.Min(Vector3.ProjectOnPlane(m_PlayerVelocity, m_GroundNormal).magnitude,
                    groundMoveSpeed * m_MoveInput.magnitude);
                m_PlayerVelocity = wish.sqrMagnitude > 0.0001f ? wish.normalized * speed : Vector3.zero;
            }
            m_PlatformCollider = col;
            RefreshPlatformAnchor();
            return true;
        }

        private Vector3 PlatformVelocity(Vector3 point) => m_PlatformDriver != null
            ? m_PlatformDriver.GetPointVelocity(point) : m_PlatformBody.GetPointVelocity(point);

        private void RefreshPlatformAnchor()
        {
            if (m_PlatformBody == null) return;
            m_PlatformLastPosition = m_PlatformBody.position;
            m_PlatformLastRotation = m_PlatformBody.rotation;
            m_PlatformLocalFeet = Quaternion.Inverse(m_PlatformLastRotation) *
                (PlatformFeet() - m_PlatformLastPosition);
            m_PlatformLastPlayerPosition = m_Tran.position;
            m_PlatformPointVelocity = PlatformVelocity(PlatformFeet());
        }

        private void FinishPlatformMove()
        {
            if (m_PlatformBody == null) return;

            // A second probe is only needed while riding. Check the NEW foot
            // position so walking off an edge cannot carry us another frame.
            bool nearbyWalkable = false;
            if (ProbeGround(out RaycastHit hit) && hit.normal.y > 0.01f)
            {
                float gap = Vector3.Dot(PlatformFeet() - hit.point, hit.normal);
                float angle = Vector3.Angle(hit.normal, Vector3.up);
                nearbyWalkable = gap >= -Mathf.Max(0.15f, m_Character.skinWidth * 2f) &&
                    gap <= Mathf.Max(m_GroundSnapDistance, m_Character.skinWidth * 1.5f) &&
                    angle <= m_Character.slopeLimit;
                if (nearbyWalkable && angle <= m_MaxPlatformSlope &&
                    TryResolvePlatform(hit.collider, out Rigidbody body) &&
                    body == m_PlatformBody)
                {
                    m_PlatformCollider = hit.collider;
                    RefreshPlatformAnchor();
                    return;
                }
                // A disallowed face of this same platform is not an ordinary floor.
                if (hit.collider.attachedRigidbody == m_PlatformBody) nearbyWalkable = false;
            }

            // Transfer momentum only into the air, not onto a nearby static floor.
            if (!nearbyWalkable)
            {
                m_PlatformPointVelocity = PlatformVelocity(PlatformFeet());
                InheritPlatformVelocity();
            }
            ClearPlatformState();
            m_IsGrounded = nearbyWalkable;
            m_OnSteepSlope = false;
            m_TimeSinceGrounded = 0f; // preserve the existing coyote jump after walking off
        }

        private void CarryWithPlatform(float dt)
        {
            if (m_PlatformBody == null)
            {
                ClearPlatformState();
                return;
            }
            Rigidbody body = m_PlatformBody;
            if (!TryResolvePlatform(m_PlatformCollider, out Rigidbody resolved) ||
                resolved != body)
            {
                // A destructible roof can disappear while its chassis keeps moving.
                if (m_PlatformDriver != null && m_PlatformDriver.isActiveAndEnabled &&
                    (m_PlatformCollider == null || !m_PlatformCollider.enabled || !m_PlatformCollider.gameObject.activeInHierarchy))
                    InheritPlatformVelocity();
                DetachMovingPlatform();
                return;
            }

            Vector3 position = body.position;
            Quaternion rotation = body.rotation;
            // A large discontinuity is a teleport, not velocity to pass to the rider.
            float expectedTravel = body.velocity.magnitude * (dt + Time.fixedDeltaTime);
            float distanceLimit = Mathf.Max(m_PlatformTeleportDistance, expectedTravel * 1.5f + 0.5f);
            float angleLimit = Mathf.Max(65f, body.angularVelocity.magnitude * Mathf.Rad2Deg *
                (dt + Time.fixedDeltaTime) * 1.5f + 10f);
            if ((position - m_PlatformLastPosition).sqrMagnitude > distanceLimit * distanceLimit ||
                Quaternion.Angle(rotation, m_PlatformLastRotation) > angleLimit ||
                (m_Tran.position - m_PlatformLastPlayerPosition).sqrMagnitude > 1f)
            {
                DetachMovingPlatform();
                return;
            }

            Vector3 targetFeet = position + rotation * m_PlatformLocalFeet;
            m_PlatformPointVelocity = PlatformVelocity(targetFeet);
            Vector3 newUp = rotation * Vector3.up;
            // Do not glue the rider onto an overturned chassis. Ground probing below
            // also applies the actual collider normal / walkable slope requirement.
            if (Vector3.Angle(newUp, Vector3.up) > m_MaxPlatformSlope)
            {
                InheritPlatformVelocity();
                DetachMovingPlatform();
                return;
            }

            Vector3 displacement = targetFeet - PlatformFeet();
            if (displacement.sqrMagnitude > 0.00000001f)
            {
                Vector3 before = m_Tran.position;
                // Do not use transform.position or parent to the body: Move retains
                // CharacterController collision resolution against the world.
                m_Character.Move(displacement);
                if (!isActiveAndEnabled || !m_Character.enabled || m_PlatformBody != body) return;
                Vector3 actual = m_Tran.position - before;
                if ((actual - displacement).sqrMagnitude > m_PlatformBlockedTolerance * m_PlatformBlockedTolerance)
                {
                    DetachMovingPlatform();
                    return;
                }
            }
            // Preserve the character's own yaw and camera pitch/roll completely.
            // Relative movement remains world-space, so movement input always follows aim.
            RefreshPlatformAnchor();
        }

        private void InheritPlatformVelocity(bool jumping = false)
        {
            if (m_PlatformBody == null) return;
            Vector3 velocity = m_PlatformPointVelocity * m_PlatformMomentumInheritance;
            if (m_MaxInheritedPlatformSpeed > 0f)
                velocity = Vector3.ClampMagnitude(velocity, m_MaxInheritedPlatformSpeed);
            // A falling car should not cancel an intentional upward jump.
            if (jumping) velocity.y = Mathf.Max(0f, velocity.y);
            m_PlayerVelocity += velocity;
        }

        private void ClearPlatformState()
        {
            m_PlatformBody = null;
            m_PlatformDriver = null;
            m_PlatformCollider = null;
            m_PlatformPointVelocity = Vector3.zero;
        }

        /// <summary>Call before an intentional teleport of this player or their support.</summary>
        public void DetachMovingPlatform()
        {
            ClearPlatformState();
            m_PlatformReattachTimer = 0.15f;
            m_IsGrounded = false;
            m_OnSteepSlope = false;
            m_TimeSinceGrounded = m_CoyoteTime + 1f;
        }

        private void OnDisable()
        {
            m_AirbornePeak = null;
            ClearPlatformState();
            m_PlatformReattachTimer = 0f;
        }

        private void GroundMove(bool jumpQueued, float dt)
        {
            // Remove the component pointing into/out of the supporting surface. The remaining
            // velocity follows the terrain instead of fighting it with a horizontal-only move.
            m_PlayerVelocity = Vector3.ProjectOnPlane(m_PlayerVelocity, m_GroundNormal);

            if (!jumpQueued)
                ApplyGroundFriction(1f, dt);
            else
                ApplyGroundFriction(0f, dt);

            Vector3 wishDir = GetHorizontalWishDirection();
            wishDir = Vector3.ProjectOnPlane(wishDir, m_GroundNormal);

            if (wishDir.sqrMagnitude > 0.0001f)
                wishDir.Normalize();
            else
                wishDir = Vector3.zero;

            m_MoveDirectionNorm = wishDir;
            float wishSpeed = m_MoveInput.magnitude * groundMoveSpeed;

            // Friction has a fixed minimum drop even at walking speed. Keep a little
            // acceleration above that drop for slow loadouts and partial stick input.
            float minAcceleration = jumpQueued || m_MinGroundResponse <= 0f
                ? 0f
                : groundDeceleration * friction + wishSpeed * m_MinGroundResponse;
            Accelerate(wishDir, wishSpeed, groundAcceleration, dt, minAcceleration);

            // Keep accumulated ground velocity tangent as terrain normals change frame-to-frame.
            m_PlayerVelocity = Vector3.ProjectOnPlane(m_PlayerVelocity, m_GroundNormal);
        }

        private void SteepSlopeMove(float dt)
        {
            // Slopes beyond CharacterController.slopeLimit are not treated as walkable. Apply
            // gravity along the slope plane, but cap the slide speed and retain limited steering.
            m_PlayerVelocity = Vector3.ProjectOnPlane(m_PlayerVelocity, m_GroundNormal);

            Vector3 gravityAlongSlope = Vector3.ProjectOnPlane(Vector3.down * gravity, m_GroundNormal);
            m_PlayerVelocity += gravityAlongSlope * dt;

            Vector3 wishDir = Vector3.ProjectOnPlane(
                GetHorizontalWishDirection(),
                m_GroundNormal);

            if (wishDir.sqrMagnitude > 0.0001f && m_SteepSlopeControl > 0f)
            {
                wishDir.Normalize();
                float wishSpeed = m_MoveInput.magnitude * groundMoveSpeed * m_SteepSlopeControl;
                Accelerate(wishDir, wishSpeed, groundAcceleration * m_SteepSlopeControl, dt);
            }

            m_PlayerVelocity = Vector3.ProjectOnPlane(m_PlayerVelocity, m_GroundNormal);

            if (m_MaxSteepSlopeSpeed > 0f && m_PlayerVelocity.magnitude > m_MaxSteepSlopeSpeed)
                m_PlayerVelocity = m_PlayerVelocity.normalized * m_MaxSteepSlopeSpeed;

            m_MoveDirectionNorm = wishDir.sqrMagnitude > 0.0001f ? wishDir.normalized : Vector3.zero;
        }

        private void AirMove(float dt)
        {
            Vector3 wishDir = GetHorizontalWishDirection();
            float inputMagnitude = m_MoveInput.magnitude;
            float wishSpeed = inputMagnitude * airMoveSpeed;
            float airControlTargetSpeed = wishSpeed;
            float accel;

            if (wishDir.sqrMagnitude > 0.0001f)
                wishDir.Normalize();

            m_MoveDirectionNorm = wishDir;

            if (Vector3.Dot(m_PlayerVelocity, wishDir) < 0f)
                accel = airDeceleration;
            else
                accel = airAcceleration;

            // Retain the original CPM-style strafe speed/acceleration settings.
            if (Mathf.Abs(m_MoveInput.z) < 0.001f && Mathf.Abs(m_MoveInput.x) > 0.001f)
            {
                wishSpeed = Mathf.Min(wishSpeed, strafeMaxSpeed);
                accel = strafeAcceleration;
            }

            Accelerate(wishDir, wishSpeed, accel, dt);

            if (airControl > 0f)
                AirControl(wishDir, airControlTargetSpeed, dt);

            m_PlayerVelocity.y -= gravity * dt;
        }

        /// <summary>Quake-style air steering that changes horizontal direction without altering vertical velocity.</summary>
        private void AirControl(Vector3 targetDir, float targetSpeed, float dt)
        {
            if (Mathf.Abs(m_MoveInput.z) < 0.001f || targetSpeed < 0.001f || targetDir.sqrMagnitude < 0.0001f)
                return;

            Vector3 horizontalVelocity = new Vector3(m_PlayerVelocity.x, 0f, m_PlayerVelocity.z);
            float speed = horizontalVelocity.magnitude;
            if (speed < 0.001f)
                return;

            Vector3 velocityDir = horizontalVelocity / speed;
            float dot = Vector3.Dot(velocityDir, targetDir);
            if (dot <= 0f)
                return;

            float steer = 32f * airControl * dot * dot * dt;
            Vector3 steeredVelocity = velocityDir * speed + targetDir * steer;
            if (steeredVelocity.sqrMagnitude > 0.0001f)
                steeredVelocity = steeredVelocity.normalized * speed;

            m_PlayerVelocity.x = steeredVelocity.x;
            m_PlayerVelocity.z = steeredVelocity.z;
        }

        private void PerformJump()
        {
            Jumped?.Invoke();
            PlayJumpSound();

            // Preserve relative horizontal movement, then inherit carrier momentum
            // once. Do not tilt the player or the mouse-look target with the car.
            m_PlayerVelocity.y = jumpForce;
            if (m_PlatformBody != null)
            {
                InheritPlatformVelocity(true);
                ClearPlatformState();
            }
            m_IsGrounded = false;
            m_OnSteepSlope = false;
            m_TimeSinceGrounded = m_CoyoteTime + 1f;
            m_JumpBufferTimer = 0f;
            m_JumpGroundLockTimer = m_JumpGroundLockTime;
        }

        private void InitializeMovementAudio()
        {
            // Keep movement audio separate from any other AudioSource already on the player.
            if (m_MovementAudioSource == null)
            {
                m_MovementAudioSource = gameObject.AddComponent<AudioSource>();
                m_MovementAudioSource.playOnAwake = false;
                m_MovementAudioSource.spatialBlend = 1f;
            }
        }

        private void UpdateFootstepSounds(float dt)
        {
            if (m_MovementAudioSource == null ||
                m_FootstepClips == null ||
                m_FootstepClips.Length == 0 ||
                !m_IsGrounded ||
                m_OnSteepSlope)
            {
                return;
            }

            // Use actual CharacterController movement, projected onto the supporting surface.
            // This stays stable on slopes and avoids counting vertical snap/gravity as footsteps.
            Vector3 surfaceVelocity = Vector3.ProjectOnPlane(m_Character.velocity, m_GroundNormal);
            float surfaceSpeed = surfaceVelocity.magnitude;
            if (surfaceSpeed < m_MinFootstepSpeed)
                return;

            float stepDistance = Mathf.Max(0.1f, m_FootstepDistance);
            m_FootstepDistanceTravelled += surfaceSpeed * dt;

            if (m_FootstepDistanceTravelled >= stepDistance)
            {
                // Do not play a burst of sounds if the frame rate stutters and several steps elapse.
                m_FootstepDistanceTravelled %= stepDistance;
                PlayFootstepSound();
            }
        }

        private void PlayFootstepSound()
        {
            int validClipCount = 0;
            for (int i = 0; i < m_FootstepClips.Length; i++)
            {
                if (m_FootstepClips[i] != null)
                    validClipCount++;
            }

            if (validClipCount == 0)
                return;

            // Avoid repeating the previous clip when there is more than one valid clip.
            bool avoidRepeat = validClipCount > 1;
            int candidateCount = 0;
            for (int i = 0; i < m_FootstepClips.Length; i++)
            {
                if (m_FootstepClips[i] != null && (!avoidRepeat || i != m_LastFootstepClipIndex))
                    candidateCount++;
            }

            int selectedCandidate = Random.Range(0, candidateCount);
            for (int i = 0; i < m_FootstepClips.Length; i++)
            {
                if (m_FootstepClips[i] == null || (avoidRepeat && i == m_LastFootstepClipIndex))
                    continue;

                if (selectedCandidate == 0)
                {
                    m_LastFootstepClipIndex = i;
                    m_MovementAudioSource.PlayOneShot(m_FootstepClips[i], m_FootstepVolume);
                    return;
                }

                selectedCandidate--;
            }
        }

        private void PlayJumpSound()
        {
            if (m_MovementAudioSource != null && m_JumpClip != null)
                m_MovementAudioSource.PlayOneShot(m_JumpClip, m_JumpVolume);
        }

        /// <summary>Add the blast to running momentum without cutting a jump short.</summary>
        public void ApplyBlast(Vector3 impulse)
        {
            float lift = impulse.y > 0f ? Mathf.Max(m_MinBlastLift, impulse.y) : 0f;
            impulse.y = 0f;
            if (m_IsGrounded && Vector3.Dot(impulse, m_GroundNormal) < 0f)
            {
                // Follow the uphill face before adding lift, instead of pushing into it.
                impulse = Vector3.ProjectOnPlane(impulse, m_GroundNormal);
            }

            m_PlayerVelocity += impulse;
            if (lift > 0f)
            {
                if (m_IsGrounded)
                    m_PlayerVelocity.y = Mathf.Max(0f, m_PlayerVelocity.y) + lift;
                else
                    m_PlayerVelocity.y = Mathf.Max(m_PlayerVelocity.y, lift);
            }

            InheritPlatformVelocity(true);
            DetachMovingPlatform();
            m_JumpBufferTimer = 0f;
            m_JumpGroundLockTimer = Mathf.Max(0.2f, m_JumpGroundLockTime);
        }

        /// <summary>Starts a world-space ballistic launch using the normal Q3 movement physics.</summary>
        public void Launch(Vector3 worldVelocity)
        {
            ResetMovementState();
            m_PlayerVelocity = worldVelocity;
            m_JumpGroundLockTimer = Mathf.Max(0.2f, m_JumpGroundLockTime);
        }

        public void ResetMovementState()
        {
            m_AirbornePeak = null;
            ClearPlatformState();
            m_PlatformReattachTimer = 0f;
            m_LastAirborneFallSpeed = 0f;
            m_PlayerVelocity = Vector3.zero;
            m_MoveDirectionNorm = Vector3.zero;
            m_MoveInput = Vector3.zero;
            m_GroundNormal = Vector3.up;
            m_IsGrounded = false;
            m_OnSteepSlope = false;
            m_GroundGap = float.PositiveInfinity;
            m_JumpBufferTimer = 0f;
            m_TimeSinceGrounded = 999f;
            m_JumpGroundLockTimer = 0f;
            m_FootstepDistanceTravelled = 0f;
        }


        private void ApplyGroundFriction(float frictionScale, float dt)
        {
            Vector3 surfaceVelocity = Vector3.ProjectOnPlane(m_PlayerVelocity, m_GroundNormal);
            float speed = surfaceVelocity.magnitude;

            if (speed < 0.0001f)
            {
                m_PlayerVelocity = Vector3.zero;
                m_PlayerFriction = 0f;
                return;
            }

            float control = speed < groundDeceleration
                ? groundDeceleration
                : speed;
            float drop = control * friction * dt * frictionScale;
            float newSpeed = Mathf.Max(0f, speed - drop);

            m_PlayerFriction = newSpeed;
            m_PlayerVelocity = surfaceVelocity * (newSpeed / speed);
        }

        public void ResetMouseLookStrafeTilt(Transform camera)
        {
            m_MouseLook.ResetStrafeTilt(camera);
        }

        /// <summary>Accelerates along a normalized direction, preserving Quake-style speed gain.</summary>
        private void Accelerate(Vector3 targetDir, float targetSpeed, float accel, float dt, float minAcceleration = 0f)
        {
            if (targetSpeed <= 0f || accel <= 0f || targetDir.sqrMagnitude < 0.0001f)
                return;

            float currentSpeed = Vector3.Dot(m_PlayerVelocity, targetDir);
            float addSpeed = targetSpeed - currentSpeed;
            if (addSpeed <= 0f)
                return;

            float accelSpeed = Mathf.Max(accel * dt * targetSpeed, minAcceleration * dt);
            if (accelSpeed > addSpeed)
                accelSpeed = addSpeed;

            m_PlayerVelocity += targetDir * accelSpeed;
        }

        private Vector3 GetHorizontalWishDirection()
        {
            // Use yaw-only forward/right vectors, so camera pitch never tilts the movement input.
            Vector3 forward = Vector3.ProjectOnPlane(m_Tran.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            forward.Normalize();

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 wishDir = right * m_MoveInput.x + forward * m_MoveInput.z;

            if (wishDir.sqrMagnitude > 1f)
                wishDir.Normalize();

            return wishDir;
        }

        public void SyncMouseLookToCurrentRotation(Transform cameraTransform = null)
        {
            m_Tran = transform;

            if (cameraTransform != null)
                m_CamTran = cameraTransform;
            else if (m_Camera != null)
                m_CamTran = m_Camera.transform;

            if (m_CamTran == null)
                return;

            m_MouseLook.Init(m_Tran, m_CamTran);
        }

        private bool TryCollectCrate(Collider contact)
        {
            if (!contact.TryGetComponent(out ItemCrate crate) &&
                !(contact.attachedRigidbody && contact.attachedRigidbody.TryGetComponent(out crate)))
                return false;
            crate.TryCollect(playerInventory);
            return true;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!TryCollectCrate(hit.collider) &&
                hit.gameObject.TryGetComponent<StatTradePickup>(out StatTradePickup corruptedCrate))
            {
                statTradeSys.TryOpen(corruptedCrate);
            }
        }
    }
}
