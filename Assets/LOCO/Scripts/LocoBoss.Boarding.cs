using UnityEngine;

public sealed partial class LocoBoss
{
    [Header("Wagon discharge")]
    [Min(0)] public float boardingDelay = 6f;
    [Min(.25f)] public float dischargeWarning = 2f;
    [Min(0)] public float dischargeDamage = 15f;
    [Tooltip("Sideways and upward launch speeds.")]
    public Vector2 dischargeLaunch = new Vector2(16f, 9f);
    public AudioClip dischargeCharge, dischargeZap;
    [Range(0, 1)] public float dischargeVolume = .65f;
    [ColorUsage(false, true)] public Color arcTint = new Color(2f, 1.24f, .025f);

    private LocoCar riddenWagon, chargedCar;
    private float boardTime, nextSpark;
    private AudioSource chargeVoice;
    private readonly Vector3[] arcs = new Vector3[8];
    private readonly RaycastHit[] sightHits = new RaycastHit[24];

    private LocoCar RiddenCar()
    {
        if (Occupied || !walker || !walker.enabled || !movement || !movement.RidingPlatform) return null;
        Transform support = movement.RidingPlatform.transform;
        for (int i = 1; i < cars.Length; i++)
            if (cars[i].transform == support) return cars[i];
        return null;
    }

    private Vector3 RiderFeet(LocoCar car)
    {
        Bounds bounds = walker.bounds;
        return car.transform.InverseTransformPoint(bounds.center - Vector3.up * bounds.extents.y);
    }

    private Vector3 RiderAim(Vector3 from)
    {
        // CharacterController.velocity excludes the platform's motion.
        Vector3 point = walker.bounds.center + Vector3.up * .15f;
        Vector3 v = riddenWagon.transform.forward * speed + Velocity;
        Vector3 delta = point - from;
        float closingSpeed = Mathf.Max(1f, bulletSpeed - Vector3.Dot(v, delta.normalized));
        return point + v * (delta.magnitude / closingSpeed);
    }

    private bool ClearShot(LocoCar gun, Vector3 from)
    {
        Vector3 delta = walker.bounds.center + Vector3.up * .15f - from;
        int n = Physics.RaycastNonAlloc(from, delta.normalized, sightHits, delta.magnitude,
            hitLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Transform hit = sightHits[i].collider.transform;
            if (!hit.IsChildOf(gun.transform) && !hit.IsChildOf(player.transform)) return false;
        }
        return n < sightHits.Length;
    }

    private void TickBoarding(float dt)
    {
        riddenWagon = RiddenCar();
        if (!riddenWagon)
        {
            if (!chargedCar) return;
            // Keep the clock through a hop in place, but never shock somebody in midair.
            if (walker && walker.enabled && movement && !movement.IsGrounded && !Occupied)
            {
                Vector3 p = RiderFeet(chargedCar);
                if (Mathf.Abs(p.x) < 3f && Mathf.Abs(p.z) < couplingDistance * .5f && p.y > .6f)
                {
                    if (chargeVoice) chargeVoice.pitch = 0f;
                    return;
                }
            }
            StopCharge();
            return;
        }
        if (chargedCar != riddenWagon)
        {
            StopCharge();
            chargedCar = riddenWagon;
        }
        boardTime += dt;
        if (boardTime < boardingDelay) return;

        float progress = Mathf.Clamp01((boardTime - boardingDelay) / dischargeWarning);
        if (dischargeCharge && dischargeVolume > 0f)
        {
            if (!chargeVoice)
            {
                chargeVoice = gameObject.AddComponent<AudioSource>();
                chargeVoice.playOnAwake = false;
                chargeVoice.spatialBlend = 0;
                chargeVoice.priority = 48;
                gameObject.AddComponent<MoonMortarPauseAudio>().Bind(chargeVoice);
            }
            // Fit a single rising sweep to the warning so it never loops just before the zap.
            float pitch = dischargeCharge.length / dischargeWarning;
            chargeVoice.pitch = Mathf.Clamp(pitch * Mathf.Lerp(.65f, 1.35f, progress), .2f, 3f);
            chargeVoice.volume = Mathf.Lerp(.28f, .85f, progress) * dischargeVolume;
            if (nextSpark == 0f)
            {
                chargeVoice.clip = dischargeCharge;
                chargeVoice.Play();
            }
        }
        Vector3 feet = RiderFeet(riddenWagon);
        if (progress >= 1f)
        {
            Sparks(riddenWagon, feet, true);
            StopCharge();
            if (dischargeZap) AudioManager.Play2D(dischargeZap, dischargeVolume, 1.12f, 48);
            Vector3 side = riddenWagon.transform.right * (feet.x < 0f ? -1f : 1f);
            player.TryApplyChunkyLaunch(side * dischargeLaunch.x + Vector3.up * dischargeLaunch.y);
            DamageTarget(dischargeDamage);
        }
        else if (boardTime >= nextSpark)
        {
            Sparks(riddenWagon, feet, false);
            nextSpark = boardTime + Mathf.Lerp(.25f, .09f, progress);
        }
    }

    private void Sparks(LocoCar car, Vector3 feet, bool burst)
    {
        Transform deck = car.transform;
        Vector3 origin = deck.TransformPoint(feet + Vector3.up * (burst ? .9f : .16f));
        int count = burst ? arcs.Length : 4;
        for (int i = 0; i < count; i++)
        {
            float angle = (i + Random.value * .4f) * (2f * Mathf.PI / count);
            Vector3 edge = new Vector3(1.95f * Mathf.Cos(angle), feet.y + Random.Range(.14f, burst ? 2f : .7f),
                3.9f * Mathf.Sin(angle));
            arcs[i] = deck.TransformPoint(edge) - origin;
        }
        ItemImpactFX.Discharge(origin, arcs, count, deck, arcTint);
    }

    private void StopCharge()
    {
        if (chargeVoice) chargeVoice.Stop();
        chargedCar = null;
        boardTime = nextSpark = 0f;
    }
}
