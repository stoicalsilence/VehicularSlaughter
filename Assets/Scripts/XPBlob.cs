using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

public class XPBlob : MonoBehaviour
{
    public static readonly List<XPBlob> ActiveBlobs = new List<XPBlob>();
    public bool IsBeingCollected { get; private set; }
    public bool IsInPool { get; private set; }
    public float XPValue { get; private set; }
    public XPBlobCollector Collector { get; private set; }
    public bool ForcedCollection { get; private set; }
    public bool IsScattering { get; private set; }
    public PlayerLevelSystem ForcedRecipient { get; private set; }
    private XPBlobPool ownerPool;
    private Tween moveTween;
    private TrailRenderer crystalTrail;

    public void Initialize(XPBlobPool pool) { ownerPool = pool; IsInPool = false; }
    public void SetInPool(bool value) { IsInPool = value; }
    public void PrepareForSpawn(float xpValue)
    {
        CancelMoveTween();
        XPValue = xpValue;
        IsBeingCollected = false;
        Collector = null;
        ForcedCollection = false;
        ForcedRecipient = null;
        IsScattering = false;
        StopTrail();
    }
    public bool TryClaim(XPBlobCollector collector)
    {
        if (IsBeingCollected || IsScattering || IsInPool || !gameObject.activeInHierarchy) return false;
        IsBeingCollected = true; Collector = collector; return true;
    }
    // Set before activation/notification so a nearby collector cannot swallow the burst.
    internal void ConfigureForced(PlayerLevelSystem recipient)
    {
        ForcedCollection = true;
        ForcedRecipient = recipient;
        IsScattering = true;
    }
    internal void Scatter(Vector3 endpoint, float duration, float arc, Material trailMaterial)
    {
        Vector3 start = transform.position;
        if (trailMaterial != null)
        {
            if (crystalTrail == null)
            {
                var child = new GameObject("Crystal XP trail");
                child.transform.SetParent(transform, false);
                crystalTrail = child.AddComponent<TrailRenderer>();
                crystalTrail.time = .18f;
                crystalTrail.minVertexDistance = .12f;
                crystalTrail.startWidth = .16f;
                crystalTrail.endWidth = 0f;
                crystalTrail.startColor = new Color(.3f,1f,.88f,.95f);
                crystalTrail.endColor = new Color(.05f,.6f,.8f,0f);
                crystalTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                crystalTrail.receiveShadows = false;
                crystalTrail.autodestruct = false;
            }
            crystalTrail.sharedMaterial = trailMaterial;
            crystalTrail.enabled = true;
            crystalTrail.Clear();
            crystalTrail.emitting = true;
        }
        moveTween = DOVirtual.Float(0f, 1f, Mathf.Max(.02f,duration), t =>
        {
            float eased = 1f - (1f-t)*(1f-t);
            transform.position = Vector3.Lerp(start, endpoint, eased) + Vector3.up * (Mathf.Sin(t*Mathf.PI)*arc);
        }).SetEase(Ease.Linear).SetTarget(this).OnComplete(() =>
        {
            moveTween = null;
            IsScattering = false;
            XPBlobCollector.NotifyBlobSpawned(this);
        });
    }
    public void SetMoveTween(Tween tween) { moveTween = tween; }
    public void ClearMoveTween() { moveTween = null; }
    public void CancelMoveTween()
    {
        Tween old = moveTween; moveTween = null;
        if (old != null && old.IsActive()) old.Kill(false);
    }
    public void ClearCollector(XPBlobCollector collector)
    {
        if (Collector != collector) return;
        Collector = null; IsBeingCollected = false;
    }
    private void StopTrail()
    {
        if (crystalTrail == null) return;
        crystalTrail.emitting = false; crystalTrail.Clear(); crystalTrail.enabled = false;
    }
    public void ResetForPool()
    {
        CancelMoveTween();
        if (Collector != null) Collector.NotifyBlobDisabled(this);
        IsBeingCollected = false; Collector = null; XPValue = 0f;
        ForcedCollection = false; ForcedRecipient = null; IsScattering = false;
        StopTrail();
    }
    public void ReturnToPool() { if (ownerPool != null) ownerPool.Return(this); }
    private void OnEnable() { if (!IsInPool && !ActiveBlobs.Contains(this)) ActiveBlobs.Add(this); }
    private void OnDisable()
    {
        ActiveBlobs.Remove(this);
        if (Collector != null) Collector.NotifyBlobDisabled(this);
        Collector = null; IsBeingCollected = false;
        CancelMoveTween(); IsScattering = false; StopTrail();
    }
}
