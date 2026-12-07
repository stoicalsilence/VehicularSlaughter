using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

public class XPBlobCollector : MonoBehaviour
{
    [Header("Collection Settings")]
    public float collectionRange = 5f;
    public float pollingRate = 0.2f;
    [SerializeField] private float minCollectionDuration = 0.08f;
    [SerializeField] private float maxCollectionDuration = 0.25f;
    [Header("Crystal XP / Forced Collection")]
    [SerializeField, Min(1f)] private float forcedTravelSpeed = 65f;
    [SerializeField, Min(.01f)] private float forcedMinDuration = .32f;
    [SerializeField, Min(.01f)] private float forcedMaxDuration = 1.8f;
    [Header("XP Progression")]
    [SerializeField] private PlayerLevelSystem levelSystem;
    [Header("Audio")]
    public AudioClip collectionStartSound;
    public AudioClip collectionFinishSound;
    [SerializeField] private float soundCooldown = 0.12f;
    public static float collectedXP;
    private static readonly List<XPBlobCollector> ActiveCollectors = new List<XPBlobCollector>();
    private readonly HashSet<XPBlob> collecting = new HashSet<XPBlob>();
    private PlayerVehicleInteractor playerOwner;
    private CarController carOwner;
    private static float nextStartSoundTime;
    private static float nextFinishSoundTime;
    private void Awake()
    {
        playerOwner = GetComponentInParent<PlayerVehicleInteractor>();
        carOwner = playerOwner == null ? GetComponentInParent<CarController>() : null;
        if (levelSystem == null) levelSystem = GetComponentInParent<PlayerLevelSystem>();
        if (levelSystem == null) Debug.LogError("XPBlobCollector: No PlayerLevelSystem assigned. Assign the player's PlayerLevelSystem in the Inspector.", this);
    }
    private void OnEnable()
    {
        if (!ActiveCollectors.Contains(this)) ActiveCollectors.Add(this);
        float interval = Mathf.Max(.02f, pollingRate);
        InvokeRepeating(nameof(PollForXP), interval, interval);
    }
    private void OnDisable()
    {
        CancelInvoke(nameof(PollForXP)); ActiveCollectors.Remove(this);
        foreach (XPBlob blob in collecting)
        {
            if (blob == null) continue;
            blob.CancelMoveTween(); blob.ClearCollector(this);
        }
        collecting.Clear();
    }
    private static XPBlobCollector FindCollector(XPBlob blob)
    {
        XPBlobCollector best = null;
        float closest = float.PositiveInfinity;
        int bestPriority = int.MaxValue;
        bool forced = blob.ForcedCollection;
        if (forced && blob.ForcedRecipient == null) return null;
        // Forced XP always follows the player, not the closest abandoned car.
        Vector3 anchor = forced ? blob.ForcedRecipient.transform.position : blob.transform.position;
        PlayerVehicleInteractor rider = forced ? blob.ForcedRecipient.GetComponentInParent<PlayerVehicleInteractor>() : null;
        for (int i = ActiveCollectors.Count - 1; i >= 0; i--)
        {
            XPBlobCollector c = ActiveCollectors[i];
            if (c == null || !c.isActiveAndEnabled) { ActiveCollectors.RemoveAt(i); continue; }
            if (c.levelSystem == null || (forced && c.levelSystem != blob.ForcedRecipient)) continue;
            float d = (anchor - c.transform.position).sqrMagnitude;
            if (!forced && d > c.collectionRange*c.collectionRange) continue;
            int priority = 0;
            if (forced && rider != null)
            {
                bool occupied = rider.IsInVehicle && c.carOwner != null && c.carOwner == rider.currentCarController;
                priority = occupied ? 0 : c.playerOwner == rider ? (rider.IsInVehicle ? 1 : 0) : 2;
            }
            if (priority > bestPriority || (priority == bestPriority && d >= closest)) continue;
            bestPriority = priority; closest = d; best = c;
        }
        return best;
    }
    public static void NotifyBlobSpawned(XPBlob blob)
    {
        if (blob == null || blob.IsBeingCollected || blob.IsScattering || blob.IsInPool) return;
        XPBlobCollector c = FindCollector(blob);
        if (c != null && blob.TryClaim(c)) c.CollectBlob(blob);
    }
    private void PollForXP()
    {
        for (int i = XPBlob.ActiveBlobs.Count - 1; i >= 0; i--)
        {
            XPBlob blob = XPBlob.ActiveBlobs[i];
            if (blob == null) { XPBlob.ActiveBlobs.RemoveAt(i); continue; }
            TryCollectBlob(blob);
        }
    }
    private bool TryCollectBlob(XPBlob blob)
    {
        if (levelSystem == null || blob == null || blob.IsBeingCollected || blob.IsScattering || blob.IsInPool) return false;
        if (blob.ForcedCollection)
        {
            if (FindCollector(blob) != this) return false;
        }
        else if ((blob.transform.position-transform.position).sqrMagnitude > collectionRange*collectionRange) return false;
        if (!blob.TryClaim(this)) return false;
        CollectBlob(blob); return true;
    }
    private void CollectBlob(XPBlob blob)
    {
        bool startingNewBatch = collecting.Count == 0;
        collecting.Add(blob);
        if (startingNewBatch) PlayCollectionStartSound();
        float distance = Vector3.Distance(blob.transform.position, transform.position);
        float minDuration = Mathf.Max(.01f,minCollectionDuration);
        float maxDuration = Mathf.Max(minDuration,maxCollectionDuration);
        float duration = Mathf.Lerp(minDuration,maxDuration,Mathf.Clamp01(distance/Mathf.Max(.001f,collectionRange)));
        Tween tween;
        if (blob.ForcedCollection)
        {
            float min = Mathf.Max(.01f,forcedMinDuration);
            duration = Mathf.Clamp(distance/Mathf.Max(1f,forcedTravelSpeed),min,Mathf.Max(min,forcedMaxDuration));
            Vector3 start = blob.transform.position;
            // Live endpoint. If the player changes collector (e.g. gets into the car),
            // the next sample can follow that new collector without restarting the tween.
            tween = DOVirtual.Float(0f,1f,duration,t =>
            {
                if (blob == null || blob.Collector != this) return;
                XPBlobCollector target = FindCollector(blob);
                Vector3 end = target != null ? target.transform.position : transform.position;
                if (blob.ForcedRecipient != null)
                {
                    var rider = blob.ForcedRecipient.GetComponentInParent<PlayerVehicleInteractor>();
                    if (rider != null && (target == null || (target.playerOwner != rider &&
                        !(rider.IsInVehicle && target.carOwner != null && target.carOwner == rider.currentCarController))))
                        end = rider.transform.position + Vector3.up*.5f;
                }
                blob.transform.position = Vector3.Lerp(start,end,t) + Vector3.up * (Mathf.Sin(t*Mathf.PI)*Mathf.Min(3f,distance*.06f));
            }).SetEase(Ease.InCubic).SetTarget(blob);
        }
        else tween = blob.transform.DOMove(transform.position,duration).SetEase(Ease.InCubic).SetTarget(blob);
        blob.SetMoveTween(tween);
        tween.OnComplete(() => { if (blob != null && blob.Collector == this) CompleteCollection(blob); });
    }
    private void CompleteCollection(XPBlob blob)
    {
        if (!collecting.Remove(blob)) return;
        if (levelSystem != null)
        {
            float xpAwarded = blob.XPValue * levelSystem.XPGainMultiplier;
            collectedXP += xpAwarded;
            levelSystem.AddXP(xpAwarded);
        }
        blob.ClearMoveTween(); blob.ReturnToPool();
        if (collecting.Count == 0) PlayCollectionFinishSound();
    }
    internal void NotifyBlobDisabled(XPBlob blob)
    {
        if (collecting.Remove(blob) && collecting.Count == 0) PlayCollectionFinishSound();
    }
    private void PlayCollectionStartSound()
    {
        if (collectionStartSound == null || Time.time < nextStartSoundTime) return;
        AudioManager.Play3D(collectionStartSound,transform.position); nextStartSoundTime = Time.time + soundCooldown;
    }
    private void PlayCollectionFinishSound()
    {
        if (collectionFinishSound == null || Time.time < nextFinishSoundTime) return;
        AudioManager.Play3D(collectionFinishSound,transform.position); nextFinishSoundTime = Time.time + soundCooldown;
    }
}
