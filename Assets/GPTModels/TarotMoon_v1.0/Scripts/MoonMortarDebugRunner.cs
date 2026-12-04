using UnityEngine;

/// <summary>Optional Editor-only test harness. Does not select a Tarot card or change the deck.</summary>
public sealed class MoonMortarDebugRunner : MonoBehaviour
{
    [SerializeField] private TarotMoonEffect moonEffect;
    [SerializeField] private TarotCardDefinition moonCard;
    [SerializeField] private HordeManager horde;
#if UNITY_EDITOR
    private ITarotEffectRuntime runtime;
    [ContextMenu("Start Moon test (Play Mode)")]
    private void StartTest()
    {
        if (!Application.isPlaying || !isActiveAndEnabled || runtime != null) return;
        if (horde == null) horde = HordeManager.Instance;
        if (horde == null || !horde.IsRunning || moonEffect == null || moonCard == null || Time.timeScale <= 0f ||
            (horde.TarotDirector != null && horde.TarotDirector.HasActiveEffect(moonCard.cardId)))
        { Debug.LogWarning("Moon test: need a running, unpaused run, assigned effect and card, and no existing active Moon effect.",this); return; }
        var context = new TarotEffectContext(horde,horde.TarotDirector,moonCard);
        if (!moonEffect.CanOffer(context)) { Debug.LogWarning("Moon test: effect configuration is invalid.",this); return; }
        try { runtime=moonEffect.Activate(context); }
        catch(System.Exception ex) { Debug.LogException(ex,this); }
    }
    [ContextMenu("Stop Moon test")]
    private void StopTest()
    {
        var old=runtime;runtime=null;
        if(old!=null)old.End();
    }
    private void Update()
    {
        if(runtime==null)return;
        if(horde==null || !horde.IsRunning || (horde.TarotDirector!=null && moonCard!=null && horde.TarotDirector.HasActiveEffect(moonCard.cardId)))
        { StopTest();return; }
        if(Time.deltaTime<=0f)return;
        try { if(!runtime.Tick(Time.deltaTime))StopTest(); }
        catch(System.Exception ex){Debug.LogException(ex,this);StopTest();}
    }
    private void OnDisable()=>StopTest();
#endif
}
