using UnityEngine;

/// <summary>Expanding dual energy pulse and local light, independent of station lifetime.</summary>
public sealed class BuddyDeploymentBurst : MonoBehaviour
{
    [SerializeField] private MeshRenderer[] waveRenderers;
    [SerializeField] private Light flash;
    [SerializeField, Min(.1f)] private float waveRadius=6.5f;
    private MaterialPropertyBlock block;
    private float age;
    private static readonly int Tint=Shader.PropertyToID("_Tint");
    private void Awake() { block=new MaterialPropertyBlock(); }
    private void Update()
    {
        age+=Time.deltaTime;
        for(int i=0;i<waveRenderers.Length;i++)
        {
            MeshRenderer r=waveRenderers[i]; if(r==null) continue;
            float t=Mathf.Clamp01((age-i*.12f)/.65f);
            r.enabled=age>=i*.12f&&t<1f;
            r.transform.localScale=Vector3.one*Mathf.Lerp(.3f,waveRadius*(1f+i*.12f),1f-Mathf.Pow(1f-t,3f));
            block.SetColor(Tint,new Color(.25f,2.8f,2.2f,(1f-t)*(1f-t)));
            r.SetPropertyBlock(block);
        }
        if(flash!=null) { flash.intensity=5f*Mathf.Pow(Mathf.Max(0f,1f-age/.32f),2f); flash.enabled=age<.32f; }
        if(age>.95f) enabled=false;
    }
}
