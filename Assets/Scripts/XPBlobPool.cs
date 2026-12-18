using System.Collections.Generic;
using UnityEngine;

public class XPBlobPool : MonoBehaviour
{
    [SerializeField] private XPBlob prefab;
    [SerializeField] private int prewarmCount = 64;
    [SerializeField] private int maxPoolSize = 512;
    private Stack<XPBlob> pool = new Stack<XPBlob>();
    public bool IsReady => prefab != null && isActiveAndEnabled &&
        (HordeManager.Instance == null || !HordeManager.Instance.LastStandActive);
    private void Awake()
    {
        if (prefab == null) return;
        for (int i = 0; i < prewarmCount; i++) Return(CreateBlob());
    }
    private XPBlob CreateBlob()
    {
        XPBlob blob = Instantiate(prefab, transform);
        blob.Initialize(this); blob.gameObject.SetActive(false); return blob;
    }
    private XPBlob Rent(Vector3 position, float xpValue)
    {
        XPBlob blob = null;
        while (pool.Count > 0 && blob == null) blob = pool.Pop();
        if (blob == null) blob = CreateBlob();
        blob.SetInPool(false); blob.PrepareForSpawn(xpValue); blob.transform.position = position;
        return blob;
    }
    public XPBlob Spawn(Vector3 position, float xpValue)
    {
        if (!IsReady) return null;
        XPBlob blob = Rent(position, xpValue);
        blob.gameObject.SetActive(true); XPBlobCollector.NotifyBlobSpawned(blob); return blob;
    }
    public XPBlob SpawnForced(Vector3 position, float xpValue, PlayerLevelSystem recipient,
        Vector3 endpoint, float scatterDuration, float arc, Material trailMaterial)
    {
        if (!IsReady) return null;
        XPBlob blob = Rent(position, xpValue);
        blob.ConfigureForced(recipient);
        blob.gameObject.SetActive(true);
        blob.Scatter(endpoint, scatterDuration, arc, trailMaterial);
        return blob;
    }
    public void Return(XPBlob blob)
    {
        if (blob == null || blob.IsInPool) return;
        blob.ResetForPool(); blob.SetInPool(true); blob.gameObject.SetActive(false);
        if (pool.Count < maxPoolSize) { blob.transform.SetParent(transform); pool.Push(blob); }
        else Destroy(blob.gameObject);
    }
}
