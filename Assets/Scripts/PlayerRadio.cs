
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using Random = UnityEngine.Random;

public sealed class PlayerRadio : MonoBehaviour
{
    [Header("References")]
    public PlayerStats playerStats;
    public PlayerGun playerGun;
    public PlayerVehicleInteractor vehicleInteractor;
    public Camera playerCamera;
    public CarController carController;
    public GameObject airstrikePrefab;
    public GameObject airstrikeExplosion;

    [Header("Airstrike")]
    public Material airstrikeMarker;
    public Color airstrikeGroundColor = new Color(.53f, .65f, .28f, .98f);
    [Min(0f)] public float airstrikeStructureDamageMultiplier = 1.5f;
    [Range(0, 1)] public float airstrikeEdgeDamage = .7f;
    [Tooltip("Bright impact ring as a fraction of the damage radius. A soft fringe shows the full reach.")]
    [Range(.3f, 1f)] public float airstrikeCoreFraction = .55f;
    [Tooltip("Horizontal and upward speed imparted by the blast (m/s).")]
    public Vector2 airstrikePlayerLaunch = new Vector2(28f, 12f);
    public Vector2 airstrikeCarLaunch = new Vector2(25f, 9f);
    private readonly System.Collections.Generic.List<MoonMortarField.GroundDisc> warnings =
        new System.Collections.Generic.List<MoonMortarField.GroundDisc>();
    public float airstrikeBaseDamageRadius = 5f;
    public float airstrikeKnockbackForce = 8f;
    public float airstrikeExplosionLifetime = 3f;
    public float airstrikeGhostRotationSpeed = 120f;

    [Header("Decoy Car")]
    [Tooltip("World model left behind by Reposition. Uses the car placement ghost if empty.")]
    [SerializeField] private GameObject decoyCarPrefab;
    [SerializeField, Min(0.1f)] private float decoyCarFuseSeconds = 4f;
    [SerializeField] private GameObject decoyCarExplosionPrefab;
    [SerializeField, Min(0.1f)] private float decoyCarExplosionLifetime = 3f;
    private PlayerInventory inventory;

    private float airstrikeGhostYaw;


    [Header("Arms")]
    public GameObject weaponArms;
    public GameObject radioArms;
    public Animator radioAnimator;

    public AnimationClip radioArmsUnequip;

    [Header("Audio")]
    public AudioClip denySound;

    [Header("Charge UI")]
    public GameObject radioUI;
    public Image chargeMeterImage;
    public float fillLerpSpeed = 10f;
    public TextMeshProUGUI promptText;

    public Color unavailableChargeColor = Color.gray;
    public Color repositionChargeColor = Color.cyan;
    public Color respawnChargeColor = Color.green;
    public Color airstrikeChargeColor = Color.red;

    public GameObject generalCooldownUI;
    public TextMeshProUGUI generalCooldownText;

    private float displayedCharge;

    [Header("Placement")]
    public GameObject carGhostPrefab;
    public GameObject airstrikeGhostPrefab;

    public LayerMask placementLayers = ~0;
    public float placementDistance = 100f;
    public float carGroundOffset = 0.5f;
    public float airstrikeGhostOffset = 0.05f;

    [Header("Animation")]
    public int animatorLayer = 0;
    public float animationBlendTime = 0.04f;

    private Quaternion weaponArmsOriginalRotation;
    private Tween armsRotationTween;

    public AudioClip radiobleep;
    public AudioClip radioNoise;
    public AudioClip repositionCarSound;
    public AudioClip resetCarSound;
    public AudioClip airSupportInbound;
    public AudioClip selectCallInSound;

    public GameObject cashInSelectParticleBlue;
    public GameObject cashInSelectParticleRed;
    private bool selectionParticlesSpawned;

    public event Action<Vector3> AirstrikeRequested;

    public enum RadioState
    {
        WeaponReady,
        Opening,
        Charging,
        Placing,
        Returning
    }

    public enum CallType
    {
        None,
        RepositionCar,
        RespawnCar,
        Airstrike
    }

    private RadioState state = RadioState.WeaponReady;
    private CallType selectedCall = CallType.None;

    private float charge;
    private bool chargeUsesToggle;
    private Coroutine openingRoutine;

    // Read-only HUD API. Gameplay remains the owner of all timers and selection.
    public RadioState State => state;
    public CallType PreviewCall => GetCallTypeForCharge();
    public CallType SelectedCall => selectedCall;
    public float Charge01 => Mathf.Clamp01(charge);
    public bool UsesToggleCharge => state == RadioState.Opening || state == RadioState.Charging
        ? chargeUsesToggle : RunOptions.ToggleRadioCharge;
    public bool CanRepositionCar => carController != null && !carController.IsVehicleWrecked;
    public bool HasValidPlacement => state == RadioState.Placing && hasValidPlacement &&
        (selectedCall != CallType.RepositionCar || CanRepositionCar);
    public bool IsInVehicle => vehicleInteractor != null && vehicleInteractor.currentCarController != null;
    public float CooldownRemaining => GetRadioCooldownRemaining();
    public float CooldownDuration { get; private set; }
    public CallType LastManualCall { get; private set; }


    private float nextRepositionTime;
    private float nextRespawnTime;
    private float nextAirstrikeTime;
    private float nextBeaconTime;
    internal float BeaconCooldownRemaining => Mathf.Max(0f, nextBeaconTime - Time.time);
    internal bool HasBeacon => inventory != null && inventory.HasItemByName("Dead Man's Beacon");

    private bool playerGunWasEnabled;
    private bool hasValidPlacement;

    private GameObject placementGhost;

    private Vector3 placementGroundPoint;
    private Quaternion placementRotation;

    private void Awake()
    {
        inventory = GetComponentInParent<PlayerInventory>();

        if (playerStats == null)
            playerStats = GetComponentInParent<PlayerStats>();

        if (playerGun == null)
            playerGun = GetComponentInParent<PlayerGun>();

        if (vehicleInteractor == null)
            vehicleInteractor = GetComponentInParent<PlayerVehicleInteractor>();

        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>(true);

        if (radioAnimator == null && radioArms != null)
            radioAnimator = radioArms.GetComponentInChildren<Animator>(true);
    }

    private void Start()
    {
        if (playerStats == null || weaponArms == null ||
            radioArms == null || playerCamera == null)
        {
            Debug.LogError("PlayerRadio: Missing required references.", this);
            enabled = false;
            return;
        }

        radioArms.SetActive(false);

        if (radioUI != null)
            radioUI.SetActive(false);

        UpdateChargeMeter();
        UpdateCooldownUI();
    }

    private void Update()
    {
        if (Time.timeScale <= 0f)
            return;

        if ((state == RadioState.Opening || state == RadioState.Charging || state == RadioState.Placing) && IsInVehicle)
            BeginReturn();
        if ((state == RadioState.Opening || state == RadioState.Charging) && chargeUsesToggle != RunOptions.ToggleRadioCharge)
            BeginReturn();

        if (state == RadioState.WeaponReady)
        {
            if (GameInput.Down(GameAction.Radio))
                OpenRadio();
        }
        else if (state == RadioState.Charging)
        {
            UpdateCharging();
        }
        else if (state == RadioState.Opening && (GameInput.Down(GameAction.CancelCall) ||
            (chargeUsesToggle && GameInput.Down(GameAction.Radio))))
        {
            BeginReturn();
        }
        else if (state == RadioState.Placing)
        {
            UpdatePlacement();
        }

        UpdateChargeMeter();
        UpdateCooldownUI();
    }

    private void OpenRadio()
    {
        if (vehicleInteractor != null &&
            vehicleInteractor.currentCarController != null)
            return;

        if (GetRadioCooldownRemaining() > 0f)
        {
            DenyCallIn();
            return;
        }

        charge = 0f;
        displayedCharge = 0f;
        selectedCall = CallType.None;
        chargeUsesToggle = RunOptions.ToggleRadioCharge;

        if (radioUI != null)
            radioUI.SetActive(true);

        if (chargeMeterImage != null)
        {
            chargeMeterImage.fillAmount = 0f;
            chargeMeterImage.color = unavailableChargeColor;
        }

        UpdateCooldownUI();

        openingRoutine = StartCoroutine(OpenRadioRoutine());
    }

    private IEnumerator OpenRadioRoutine()
    {
        state = RadioState.Opening;

        if (playerGun != null)
        {
            playerGunWasEnabled = playerGun.enabled;
            playerGun.enabled = false;
        }

        weaponArmsOriginalRotation = weaponArms.transform.localRotation;

        armsRotationTween?.Kill();

        armsRotationTween = weaponArms.transform.DOLocalRotate(weaponArmsOriginalRotation.eulerAngles + new Vector3(90f, 0f, 0f), 0.5f).SetEase(Ease.InOutCubic);

        yield return new WaitForSeconds(0.5f);

        AudioManager.Play2D(radiobleep, 0.3f);
        AudioManager.Play2D(radioNoise, 0.6f);

        radioArms.SetActive(true);

        state = RadioState.Charging;
        FirstRunHints.Complete(FirstRunHints.Tip.Radio);
        openingRoutine = null;

        UpdateChargePrompt();
    }

    private void UpdateCharging()
    {
        if (GameInput.Down(GameAction.CancelCall))
        {
            BeginReturn();
            return;
        }

        if (chargeUsesToggle && (GameInput.Down(GameAction.ConfirmCall) || GameInput.Down(GameAction.Radio)))
        {
            SelectCallIn();
            return;
        }

        if (chargeUsesToggle || GameInput.Held(GameAction.Radio))
        {
            charge = Mathf.Min(
                1f,
                charge + playerStats.radioChargeRate * Time.deltaTime
            );

            UpdateChargeMeter();
            UpdateChargePrompt();
        }
        else
        {
            SelectCallIn();
        }
    }

    private void UpdateChargeMeter()
    {
        if (chargeMeterImage == null)
            return;

        displayedCharge = Mathf.Lerp(
            displayedCharge,
            charge,
            Time.deltaTime * fillLerpSpeed
        );

        chargeMeterImage.fillAmount = displayedCharge;

        switch (GetCallTypeForCharge())
        {
            case CallType.RepositionCar:
                chargeMeterImage.color = repositionChargeColor;
                break;

            case CallType.RespawnCar:
                chargeMeterImage.color = respawnChargeColor;
                break;

            case CallType.Airstrike:
                chargeMeterImage.color = airstrikeChargeColor;
                break;

            default:
                chargeMeterImage.color = unavailableChargeColor;
                break;
        }
    }

    private void UpdateChargePrompt()
    {
        if (promptText == null)
            return;

        if (RunChallenge.OnFoot && charge < .9999f)
        {
            promptText.text = "CHARGING AIRSTRIKE";
        }
        else if (charge < 1f / 3f)
        {
            promptText.text = (chargeUsesToggle ? "PRESS " : "RELEASE ") + GameInput.Display(chargeUsesToggle
                ? GameAction.ConfirmCall : GameAction.Radio).ToUpperInvariant() + " TO CANCEL";
        }
        else if (charge < 2f / 3f)
        {
            promptText.text = CanRepositionCar ? "REPOSITION CAR" : chargeUsesToggle
                ? "REPOSITION UNAVAILABLE / CHARGING FOR RESPAWN" : "REPOSITION UNAVAILABLE / HOLD FOR RESPAWN";
        }
        else if (charge < 0.9999f)
        {
            promptText.text = "RESPAWN CAR";
        }
        else
        {
            promptText.text = "AIRSTRIKE";
        }
    }

    private void SelectCallIn()
    {
        selectedCall = GetCallTypeForCharge();
        if (selectedCall == CallType.None)
        {
            if (charge >= 1f / 3f && charge < 2f / 3f && !CanRepositionCar)
                DenyCallIn();
            else
                BeginReturn();
            return;
        }

        AudioManager.Play2D(selectCallInSound);

        if (radioUI != null)
            radioUI.SetActive(false);

        if (selectedCall != CallType.Airstrike &&
            carController == null)
        {
            Debug.LogError("PlayerRadio: No CarController assigned.", this);
            BeginReturn();
            return;
        }

        CreatePlacementGhost();
    }

    private float GetRadioCooldownRemaining()
    {
        float repositionRemaining =
            nextRepositionTime - Time.time;

        float respawnRemaining =
            nextRespawnTime - Time.time;

        float airstrikeRemaining =
            nextAirstrikeTime - Time.time;

        return Mathf.Max(
            0f,
            repositionRemaining,
            respawnRemaining,
            airstrikeRemaining
        );
    }

    private void DenyCallIn()
    {
        if (denySound != null)
            AudioManager.Play2D(denySound, 1f);

        BeginReturn();
    }

    private void CreatePlacementGhost()
    {
        selectionParticlesSpawned = false;

        GameObject prefab = selectedCall == CallType.Airstrike
            ? airstrikeGhostPrefab
            : carGhostPrefab;

        if (prefab == null)
        {
            Debug.LogError("PlayerRadio: Missing placement ghost prefab.", this);
            BeginReturn();
            return;
        }

        placementGhost = Instantiate(prefab);

        Collider[] ghostColliders =
            placementGhost.GetComponentsInChildren<Collider>(true);

        foreach (Collider ghostCollider in ghostColliders)
            ghostCollider.enabled = false;

        hasValidPlacement = false;

        state = RadioState.Placing;

        if (selectedCall == CallType.Airstrike)
        {
            airstrikeGhostYaw = 0f;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_Color", airstrikeGroundColor);
            tint.SetColor("_EmissionColor", airstrikeGroundColor.linear);
            foreach (var mesh in placementGhost.GetComponentsInChildren<MeshRenderer>(true))
                mesh.SetPropertyBlock(tint);
        }

        if (promptText != null)
        {
            promptText.text =
                GameInput.Display(GameAction.CancelCall) + ": Cancel";
        }
    }

    private void UpdatePlacement()
    {
        // The car can be destroyed after reposition was selected.
        if (selectedCall == CallType.RepositionCar && !CanRepositionCar)
        {
            DenyCallIn();
            return;
        }

        if (GameInput.Down(GameAction.CancelCall) ||
            (selectedCall != CallType.Airstrike &&
             GameInput.Down(GameAction.AlternateCall)))
        {
            BeginReturn();
            return;
        }

        if (selectedCall == CallType.Airstrike && GameInput.Held(GameAction.AlternateCall))
        {
            airstrikeGhostYaw +=
                airstrikeGhostRotationSpeed * Time.deltaTime;

            airstrikeGhostYaw = Mathf.Repeat(airstrikeGhostYaw, 360f);
        }

        UpdatePlacementGhost();

        if (GameInput.Down(GameAction.ConfirmCall))
            ConfirmCallIn();
    }

    private void UpdatePlacementGhost()
    {
        RaycastHit hit;

        if (!TryGetPlacementHit(out hit))
        {
            hasValidPlacement = false;

            if (placementGhost != null)
                placementGhost.SetActive(false);

            return;
        }

        hasValidPlacement = true;

        placementGroundPoint = hit.point;

        if (selectedCall == CallType.Airstrike)
        {
            placementRotation = Quaternion.Euler(
                0f,
                airstrikeGhostYaw,
                0f
            );

            placementGhost.transform.SetPositionAndRotation(
                hit.point + Vector3.up * airstrikeGhostOffset,
                placementRotation
            );
        }
        else
        {
            placementRotation = Quaternion.Euler(
                0f,
                carController.transform.eulerAngles.y,
                0f
            );

            placementGhost.transform.SetPositionAndRotation(
                hit.point + Vector3.up * carGroundOffset,
                placementRotation
            );
        }

        if (!placementGhost.activeSelf)
            placementGhost.SetActive(true);

        if (!selectionParticlesSpawned)
        {
            if (selectedCall == CallType.Airstrike)
            {
                GameObject particles = Instantiate(cashInSelectParticleRed, placementGhost.transform.position + Vector3.up * 2f, Quaternion.identity);
                Destroy(particles, 2f);
            }
            else
            {
                GameObject particles = Instantiate(cashInSelectParticleBlue, placementGhost.transform.position + Vector3.up * 2f, Quaternion.identity);
                Destroy(particles, 2f);
            }

            selectionParticlesSpawned = true;
        }
    }

    private bool TryGetPlacementHit(out RaycastHit bestHit)
    {
        Ray ray = playerCamera.ViewportPointToRay(
            new Vector3(0.5f, 0.5f, 0f)
        );

        RaycastHit[] hits = Physics.RaycastAll(
            ray,
            placementDistance,
            placementLayers,
            QueryTriggerInteraction.Ignore
        );

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            Transform hitTransform = hit.collider.transform;

            if (hitTransform == transform ||
                hitTransform.IsChildOf(transform))
                continue;

            if (carController != null &&
                (hitTransform == carController.transform ||
                 hitTransform.IsChildOf(carController.transform)))
                continue;

            if (placementGhost != null &&
                (hitTransform == placementGhost.transform ||
                 hitTransform.IsChildOf(placementGhost.transform)))
                continue;

            bestHit = hit;
            return true;
        }

        bestHit = default;
        return false;
    }

    private void ConfirmCallIn()
    {
        // Recheck at execution time before teleporting or spending any cooldown.
        if (selectedCall == CallType.RepositionCar && !CanRepositionCar)
        {
            DenyCallIn();
            return;
        }

        if (!hasValidPlacement)
            return;

        switch (selectedCall)
        {
            case CallType.RepositionCar:
                TeleportCar(leaveDecoy: true);

                AudioManager.Play2D(repositionCarSound, 0.3f);

                nextRepositionTime =
                Time.time + playerStats.radioRepositionCooldown;
                CooldownDuration = Mathf.Max(0f, playerStats.radioRepositionCooldown);
                LastManualCall = CallType.RepositionCar;
                GameObject particlesBlueReposition = Instantiate(cashInSelectParticleBlue, placementGhost.transform.position + Vector3.up * 2f, Quaternion.identity);
                Destroy(particlesBlueReposition, 2f);

                break;

            case CallType.RespawnCar:

                TeleportCar();
                carController.RespawnVehicle();

                AudioManager.Play2D(resetCarSound, 0.3f);

                nextRespawnTime =
                Time.time + playerStats.radioRespawnCooldown;
                CooldownDuration = Mathf.Max(0f, playerStats.radioRespawnCooldown);
                LastManualCall = CallType.RespawnCar;
                GameObject particlesBlueRespawn = Instantiate(cashInSelectParticleBlue, placementGhost.transform.position + Vector3.up, Quaternion.identity);
                Destroy(particlesBlueRespawn, 2f);

                break;

            case CallType.Airstrike:

                nextAirstrikeTime =
                    Time.time + playerStats.radioAirstrikeCooldown;
                CooldownDuration = Mathf.Max(0f, playerStats.radioAirstrikeCooldown);
                LastManualCall = CallType.Airstrike;

                AudioManager.Play2D(airSupportInbound, 0.3f);

                StartCoroutine(AirstrikeDelayRoutine(
                    placementGroundPoint,
                    placementRotation
                ));

                GameObject particles = Instantiate(cashInSelectParticleRed, placementGhost.transform.position + Vector3.up, Quaternion.identity);
                Destroy(particles, 2f);
                break;
        }

        BeginReturn();
    }

    private void TeleportCar(bool leaveDecoy = false)
    {
        Vector3 destination =
            placementGroundPoint + Vector3.up * carGroundOffset;

        Transform carTransform = carController.transform;

        Rigidbody carBody = carController.GetComponent<Rigidbody>();
        Vector3 departurePosition = carBody != null ? carBody.position : carTransform.position;
        Quaternion departureRotation = carBody != null ? carBody.rotation : carTransform.rotation;

        if (carBody != null)
        {
            carBody.velocity = Vector3.zero;
            carBody.angularVelocity = Vector3.zero;

            carBody.position = destination;
            carBody.rotation = placementRotation;

            carBody.WakeUp();
        }
        else
        {
            carTransform.SetPositionAndRotation(
                destination,
                placementRotation
            );
        }

        Physics.SyncTransforms();

        GameObject decoyPrefab = decoyCarPrefab != null ? decoyCarPrefab : carGhostPrefab;
        if (leaveDecoy && inventory != null && inventory.GetStacksByName(DecoyCar.ItemName) > 0 &&
            decoyPrefab != null)
        {
            GameObject decoy = Instantiate(decoyPrefab, departurePosition, departureRotation);
            decoy.name = DecoyCar.ItemName;
            decoy.AddComponent<DecoyCar>().Arm(HordeManager.Instance, decoyCarFuseSeconds,
                decoyCarExplosionPrefab, decoyCarExplosionLifetime, carController.GetComponent<CarStats>());
        }
    }

    /// <summary>
    /// Item-triggered airstrike at a marked special enemy's death position.
    /// Does not consume radio charge or modify manual radio cooldowns.
    /// Uses existing damage, delay, visuals, Matchbox synergy and AirstrikeRequested event.
    /// </summary>
    public void RequestBeaconAirstrike(Vector3 deathPosition)
    {
        if (!isActiveAndEnabled || playerStats == null || BeaconCooldownRemaining > 0f)
            return;

        nextBeaconTime = Time.time + .25f * playerStats.radioAirstrikeCooldown;
        Quaternion direction = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        if (airSupportInbound != null)
            AudioManager.Play2D(airSupportInbound, 0.3f);
        StartCoroutine(AirstrikeDelayRoutine(deathPosition, direction));
    }

    private IEnumerator AirstrikeDelayRoutine(Vector3 targetPosition, Quaternion targetRotation)
    {
        float delay = Mathf.Max(0f, playerStats.radioAirstrikeDelay);
        float scale = playerStats.radioAirstrikeScale;
        int span = inventory != null && inventory.HasItemByName("Matchbox") ? inventory.GetStacksByName("Matchbox") +1 : 1;
        var generator = HordeManager.Instance != null ? HordeManager.Instance.TarotTerrain : null;
        Terrain terrain = generator != null ? generator.terrain : Terrain.activeTerrain;

        Vector3 spacing = targetRotation * Vector3.forward * 10f;
        // Snapshot the salvo at placement so upgrades during the delay cannot move the warnings.
        for (int i = -span; i <= span; i++)
        {
            Vector3 point = targetPosition + spacing * i;
            if (terrain != null) point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
            float modifier = i == 0 ? 0f : Mathf.Abs(i) == 1 ? -.3f : -.45f;
            float radius = airstrikeBaseDamageRadius * (scale + modifier);
            StartCoroutine(StrikeImpact(terrain, point, radius, scale, delay + 1.2f + .2f * i,
                i < span ? spacing : Vector3.zero));
        }
        yield return new WaitForSeconds(delay);
        AirstrikeRequested?.Invoke(targetPosition);
        if (airstrikePrefab != null)
        {
            var plane = Instantiate(airstrikePrefab, targetPosition + Vector3.up * (scale > 6 ? 26f : 20f), targetRotation);
            Destroy(plane, 1.98f);
        }
    }

    private IEnumerator StrikeImpact(Terrain terrain, Vector3 point, float radius, float scale, float delay, Vector3 nextOffset)
    {
        MoonMortarField.GroundDisc marker = null;
        if (airstrikeMarker != null && terrain != null && radius > 0f)
        {
            marker = new MoonMortarField.GroundDisc(null, terrain, point, radius, .12f, airstrikeMarker, "Airstrike warning", highContrast: true);
            warnings.Add(marker);
        }
        for (float t = 0f; t < delay; t += Time.deltaTime)
        {
            marker?.Update(t / delay, airstrikeGroundColor, .27f, false, airstrikeCoreFraction);
            yield return null;
        }
        AirstrikeBlast(point, radius, scale, nextOffset);
        if (marker == null) yield break;

        // Carry the explosion across the softer outer damage zone.
        for (float t = 0f; t < 1f; t += Time.deltaTime / .32f)
        {
            Color wave = airstrikeGroundColor;
            wave.a *= 1f - t;
            marker.Update(1f, wave, 0f, false, airstrikeCoreFraction, t);
            yield return null;
        }
        warnings.Remove(marker);
        marker.Dispose();
    }

    private void OnDestroy() => ClearWarnings();

    private void ClearWarnings()
    {
        foreach (var marker in warnings) marker.Dispose();
        warnings.Clear();
    }

    public void DoAirStrikeExplosion(Vector3 point, float scaleMod)
    {
        float scale = playerStats.radioAirstrikeScale;
        AirstrikeBlast(point, airstrikeBaseDamageRadius * (scale + scaleMod), scale, Vector3.zero);
    }

    private void AirstrikeBlast(Vector3 point, float radius, float scale, Vector3 nextOffset)
    {
        float damage = playerStats.radioAirstrikeDamage * playerStats.radioAirstrikeDamageMultiplier;
        ExplosionUtility.Explode(airstrikeExplosion, point, point + Vector3.up * 2f,
            radius, damage, airstrikeKnockbackForce, scale, airstrikeExplosionLifetime, airstrikeEdgeDamage,
            airstrikeStructureDamageMultiplier, inventory);

        // Only enemies and structures take damage. Use the existing launch grace for overlapping blasts.
        if (radius <= 0f) return;
        if (inventory != null && inventory.NapalmStacks > 0 && carController != null &&
            carController.TryGetComponent(out CarFireTrail fire))
            fire.IgniteNapalm(point, radius, inventory.NapalmStacks);
        if (!IsInVehicle && playerStats.TryGetComponent(out PlayerHealth health))
        {
            Vector3 impulse = BlastImpulse(health.transform.position, point, radius, airstrikePlayerLaunch, nextOffset);
            if (impulse.sqrMagnitude > 0f) health.TryApplyChunkyLaunch(impulse);
        }
        if (carController != null)
        {
            Vector3 impulse = BlastImpulse(carController.transform.position, point, radius, airstrikeCarLaunch, nextOffset);
            if (impulse.sqrMagnitude > 0f) carController.LaunchFromAirstrike(impulse);
        }
    }

    private static Vector3 BlastImpulse(Vector3 position, Vector3 point, float radius, Vector2 launch, Vector3 nextOffset)
    {
        Vector3 delta = position - point;
        delta.y = 0f;
        if (delta.sqrMagnitude > radius * radius) return Vector3.zero;
        // Blasts are 0.2s apart, inside the 0.75s launch grace. Reserve the push for
        // the nearest impact instead of spending it on the edge of the first one.
        if ((delta - nextOffset).sqrMagnitude < delta.sqrMagnitude) return Vector3.zero;
        float strength = Mathf.SmoothStep(1f, .55f, delta.magnitude / radius);
        Vector3 away = delta.sqrMagnitude > .001f ? delta.normalized : Vector3.forward;
        return (away * launch.x + Vector3.up * launch.y) * strength;
    }

    private void BeginReturn()
    {
        if (state == RadioState.Returning ||
            state == RadioState.WeaponReady)
            return;

        if (openingRoutine != null)
        {
            StopCoroutine(openingRoutine);
            openingRoutine = null;
        }

        if (radioUI != null)
            radioUI.SetActive(false);
        if (promptText != null)
            promptText.text = "";

        StartCoroutine(ReturnToWeaponRoutine());
    }

    internal void ShutDownForDeath()
    {
        StopAllCoroutines();
        ClearWarnings();
        openingRoutine = null;
        armsRotationTween?.Kill();
        if (placementGhost != null) Destroy(placementGhost);
        if (weaponArms != null) weaponArms.SetActive(false);
        if (radioArms != null) radioArms.SetActive(false);
    }

    private IEnumerator ReturnToWeaponRoutine()
    {
        state = RadioState.Returning;

        if (placementGhost != null)
        {
            Destroy(placementGhost);
            placementGhost = null;
        }

        hasValidPlacement = false;

        // Cancelling during the opening delay can leave the radio animator inactive.
        if (radioArms.activeInHierarchy)
        {
            yield return PlayAnimationAndWait(radioAnimator, radioArmsUnequip);
            AudioManager.Play2D(radiobleep, 0.3f);
        }
        radioArms.SetActive(false);

        armsRotationTween?.Kill();

        armsRotationTween = weaponArms.transform.DOLocalRotate(
            weaponArmsOriginalRotation.eulerAngles,
            0.5f
        ).SetEase(Ease.InOutCubic);

        yield return new WaitForSeconds(0.5f);

        charge = 0f;
        selectedCall = CallType.None;

        UpdateChargeMeter();

        if (playerGun != null)
            playerGun.enabled = playerGunWasEnabled;

        state = RadioState.WeaponReady;
    }

    private IEnumerator PlayAnimationAndWait(
        Animator animator,
        AnimationClip clip)
    {
        if (animator == null || clip == null)
            yield break;

        int stateHash = Animator.StringToHash(clip.name);

        if (!animator.HasState(animatorLayer, stateHash))
        {
            Debug.LogError(
                "PlayerRadio: Animator state not found: " + clip.name,
                this
            );

            yield break;
        }

        animator.CrossFadeInFixedTime(
            stateHash,
            animationBlendTime,
            animatorLayer,
            0f
        );

        float elapsed = 0f;
        float timeout = Mathf.Max(clip.length * 3f, 1f);

        while (elapsed < timeout)
        {
            if (animator == null || !animator.isActiveAndEnabled)
                yield break;

            AnimatorStateInfo info =
                animator.GetCurrentAnimatorStateInfo(animatorLayer);

            if (info.shortNameHash == stateHash &&
                info.normalizedTime >= 1f)
                yield break;

            elapsed += Time.deltaTime;

            yield return null;
        }

        Debug.LogWarning(
            "PlayerRadio: Animation timed out: " + clip.name,
            this
        );
    }

    private CallType GetCallTypeForCharge()
    {
        if (RunChallenge.OnFoot && charge < .9999f) return CallType.None;
        if (charge < 1f / 3f)
            return CallType.None;

        if (charge < 2f / 3f)
            return CanRepositionCar ? CallType.RepositionCar : CallType.None;

        if (charge < 0.9999f)
            return CallType.RespawnCar;

        return CallType.Airstrike;
    }

    private void UpdateCooldownUI()
    {
        if (generalCooldownUI == null && generalCooldownText == null)
            return;

        float remaining = GetRadioCooldownRemaining();

        bool onCooldown = remaining > 0f;

        if (generalCooldownUI != null &&
            generalCooldownUI.activeSelf != onCooldown)
        {
            generalCooldownUI.SetActive(onCooldown);
        }

        if (generalCooldownText != null)
        {
            generalCooldownText.text = onCooldown
                ? Mathf.CeilToInt(remaining) + "s"
                : "(" + GameInput.Display(GameAction.Radio).ToUpperInvariant() + ")";
        }
    }
}
