using UnityEngine;

[DisallowMultipleComponent]
public sealed class HealthPickup : MonoBehaviour
{
    private enum PickupType { PlayerHealth, VehicleHealth }

    [SerializeField] private PickupType pickupType;
    [SerializeField] private Transform spinningModel;
    [SerializeField] private AudioClip pickupSound;
    [SerializeField, Min(0f)] private float collectionDelay = 0.8f;

    private const float RestoreFraction = 0.25f;
    private const float CollectionAnimationDuration = 0.25f;
    private Vector3 modelRestPosition;
    private Vector3 modelRestScale;
    private Vector3 collectionStartPosition;
    private float spawnedAt;
    private float collectedAt;
    private bool consumed;

    private void Awake()
    {
        if ((pickupType == PickupType.PlayerHealth && RunChallenge.NoRegen) ||
            (pickupType == PickupType.VehicleHealth && RunChallenge.OnFoot))
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        spawnedAt = Time.time;
        if (spinningModel != null)
        {
            modelRestPosition = spinningModel.localPosition;
            modelRestScale = spinningModel.localScale;
            UpdateModel();
        }
    }

    private void Update()
    {
        if (spinningModel == null)
            return;

        spinningModel.Rotate(0f, 85f * Time.deltaTime, 0f, Space.Self);
        UpdateModel();
    }

    private void UpdateModel()
    {
        if (consumed)
        {
            float progress = Mathf.Clamp01((Time.time - collectedAt) / CollectionAnimationDuration);
            spinningModel.localPosition = collectionStartPosition + Vector3.up * (0.6f * progress);
            spinningModel.localScale = modelRestScale * (1f - progress + 0.3f * Mathf.Sin(progress * Mathf.PI));
            return;
        }

        float age = Time.time - spawnedAt;
        float arrival = collectionDelay > 0f ? Mathf.Clamp01(age / collectionDelay) : 1f;
        float lift = Mathf.SmoothStep(-0.65f, 0f, arrival) + 0.24f * Mathf.Sin(arrival * Mathf.PI);
        float hover = 0.12f * arrival * Mathf.Sin(age * 3f);
        spinningModel.localPosition = modelRestPosition + Vector3.up * (lift + hover);
        spinningModel.localScale = modelRestScale * Mathf.SmoothStep(0.35f, 1f, arrival);
    }

    private void OnTriggerEnter(Collider other) => TryCollect(other);
    private void OnTriggerStay(Collider other) => TryCollect(other);

    private void TryCollect(Collider other)
    {
        if (consumed || !isActiveAndEnabled || Time.time < spawnedAt + collectionDelay || other.isTrigger)
            return;

        PlayerHealth player = other.GetComponentInParent<PlayerHealth>();
        CarController car = other.GetComponentInParent<CarController>();
        if (pickupType == PickupType.PlayerHealth)
        {
            if (player == null && car != null && !car.IsVehicleWrecked)
            {
                foreach (PlayerVehicleInteractor occupant in car.GetComponentsInChildren<PlayerVehicleInteractor>())
                {
                    if (!occupant.IsInVehicle || occupant.currentCarController != car)
                        continue;

                    player = occupant.GetComponent<PlayerHealth>();
                    if (CanHeal(player))
                        break;
                }
            }

            if (!CanHeal(player))
                return;

            Consume();
            if (player.Heal(player.MaxHealth * RestoreFraction) > 0f)
                player.PlayPickupFlash(new Color32(55, 238, 120, 55));
            return;
        }

        if (car == null && player != null && player.isActiveAndEnabled && player.CurrentHealth > 0f &&
            player.TryGetComponent(out PlayerRadio radio))
            car = radio.carController;

        if (car == null || !car.CanRepairVehicle || car.currentVehicleHealth >= car.MaxVehicleHealth)
            return;

        Consume();
        car.RepairVehicle(car.MaxVehicleHealth * RestoreFraction);
        if (player == null)
            player = car.GetComponentInChildren<PlayerHealth>();
        if (player == null && car.AssignedRadio != null)
            player = car.AssignedRadio.GetComponent<PlayerHealth>();
        if (player != null)
            player.PlayPickupFlash(new Color32(55, 183, 255, 55));
    }

    private static bool CanHeal(PlayerHealth player)
    {
        return player != null && player.isActiveAndEnabled &&
               player.CurrentHealth > 0f && player.CurrentHealth < player.MaxHealth;
    }

    private void Consume()
    {
        consumed = true;
        collectedAt = Time.time;
        if (spinningModel != null)
            collectionStartPosition = spinningModel.localPosition;
        if (pickupSound != null)
            AudioManager.Play3D(pickupSound, transform.position);

        Destroy(gameObject, CollectionAnimationDuration);
    }
}
