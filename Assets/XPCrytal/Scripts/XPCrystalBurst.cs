using UnityEngine;

/// <summary>Two expanding planar energy waves and a short local light flash. No damage or physics.</summary>
public sealed class XPCrystalBurst : MonoBehaviour
{
    [SerializeField] private MeshRenderer[] waves;
    [SerializeField] private Light flash;
    private MaterialPropertyBlock block;
    private float age;
    private static readonly int Tint = Shader.PropertyToID("_Tint");
    private void Awake() { block = new MaterialPropertyBlock(); }
    private void Update()
    {
        age += Time.deltaTime;
        if (waves != null)
        for (int i=0;i<waves.Length;i++)
        {
            if (waves[i] == null) continue;
            float t = Mathf.Clamp01((age-i*.075f)/.46f);
            waves[i].enabled = age >= i*.075f && t < 1f;
            float radius = Mathf.Lerp(.4f,5.1f+i*1.1f,1f-Mathf.Pow(1f-t,3f));
            waves[i].transform.localScale = Vector3.one*radius;
            block.SetColor(Tint,new Color(.25f,2.1f,1.8f,(1f-t)*(1f-t)*.85f));
            waves[i].SetPropertyBlock(block);
        }
        if (flash != null) { flash.intensity=4.5f*Mathf.Pow(Mathf.Max(0f,1f-age/.28f),2f); flash.enabled=age<.28f; }
        if (age > .65f) enabled = false;
    }
}
