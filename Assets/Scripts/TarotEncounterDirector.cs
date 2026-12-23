using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>Presentation, exclusive modal ownership and effect dispatch. No curse mechanics are hardcoded.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class TarotEncounterDirector : MonoBehaviour
{
    public enum PresentResult { Busy, Unavailable, Opened }
    private enum Phase { Closed, Reveal, Ready, Seal }
    public static bool IsModalOpen => owner!=null && owner.IsOpen;
    private static TarotEncounterDirector owner;

    [Header("Run and deck")]
    [SerializeField] private HordeManager horde;
    [SerializeField] private TarotCardDefinition[] deck = new TarotCardDefinition[0];
    [Tooltip("TEST ONLY. No gameplay effects are executed, even if an effect is assigned.")]
    [SerializeField] private bool previewMode;
    [SerializeField] private bool allowRepeatWhenExhausted;
    [SerializeField, Range(.05f,1f)] private float repeatedCategoryWeight = .25f;

    [Tooltip("Optional Play Mode test hotkey. None disables it. Only works in Preview Mode.")]
    [SerializeField] private KeyCode previewHotkey = KeyCode.None;
    [Header("3D preview")]
    // Legacy installer serialization only; live cards must have their own preview prefab.
    [SerializeField, HideInInspector] private GameObject fallbackCardPrefab;
    [SerializeField, Range(8,31)] private int previewLayer = 30;
    [SerializeField] private Vector3 previewOrigin = new Vector3(0,-5000,0);
    [SerializeField, Range(128,1024)] private int textureWidth = 512;
    [SerializeField, Range(128,1536)] private int textureHeight = 768;
    [SerializeField, Range(.5f,.98f)] private float previewFill = .90f;
    [SerializeField, Range(0,15)] private float hoverTilt = 7f;
    [SerializeField, Range(15,120)] private int previewRefreshHz = 60;
    [Header("UI references")]
    [SerializeField] private GameObject menuRoot;
    [SerializeField] private CanvasGroup menuGroup;
    [SerializeField] private RectTransform content;
    [SerializeField] private HUDTarotCard[] cards = new HUDTarotCard[3];
    [SerializeField] private TextMeshProUGUI eyebrow, heading, footer;
    [SerializeField] private HUDTarotAtmosphere atmosphere;
    [SerializeField] private HUDParticleBurst sealParticles, revealParticles;
    [Tooltip("Optional other modal roots. A tarot draw waits until none are active.")]
    [SerializeField] private GameObject[] modalBlockers = new GameObject[0];
    [Tooltip("Optional radio prompt root, hidden for the duration of a tarot choice.")]
    [SerializeField] private GameObject radioUI;
    [Header("Unscaled presentation")]
    [SerializeField, Min(.05f)] private float dealDuration = .42f;
    [SerializeField, Min(0f)] private float dealStagger = .09f;
    [SerializeField, Min(.05f)] private float flipDuration = .36f;
    [SerializeField, Min(0f)] private float flipStagger = .11f;
    [SerializeField, Min(.15f)] private float sealDuration = .55f;
    [SerializeField, Range(0f,.15f)] private float hoverLiftScale = .045f;
    [SerializeField, Range(0f,.18f)] private float sealPunch = .09f;
    [SerializeField] private Color gold = new Color32(213,195,154,255);
    [SerializeField] private Color sealColor = new Color32(229,161,116,255);
    [SerializeField, Range(0,64)] private int ambientEmbers = 40;
    [SerializeField, Range(0f,1f)] private float auraOpacity = .10f;
    [SerializeField, Range(0f,1f)] private float emberOpacity = .50f;
    [SerializeField, Range(0f,1f)] private float shockwaveOpacity = .75f;
    [Header("Optional audio")]
    [SerializeField] private AudioClip arrivalSound, dealSound, flipSound, hoverSound, sealSound;
    [SerializeField, Range(0f,1f)] private float arrivalVolume=.45f, dealVolume=.24f, flipVolume=.35f, hoverVolume=.13f, sealVolume=.55f;

    private readonly UnityAction[] clickListeners = new UnityAction[3];
    private int offerCount;
    internal int DrawnCount => chosenIds.Count;
    private readonly TarotCardDefinition[] offers = new TarotCardDefinition[3];
    private readonly List<TarotCardDefinition> candidates = new List<TarotCardDefinition>(24);
    private readonly HashSet<string> candidateIds = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> chosenIds = new HashSet<string>(StringComparer.Ordinal);
    // Ordered history, separate from active effects and the unique-ID retirement set.
    // Repeated selections (when fallback is enabled) are distinct entries.
    private readonly List<TarotCardDefinition> selectedHistory = new List<TarotCardDefinition>(8);
    private readonly System.Random random = new System.Random();
    private readonly bool[] dealt = new bool[3], flipped = new bool[3], revealed = new bool[3];
    private readonly float[] poseYaw = new float[3], posePitch = new float[3], poseLight = new float[3], hoverAmount = new float[3];
    private sealed class ActiveEffect { public TarotCardDefinition card; public ITarotEffectRuntime runtime; }
    private readonly List<ActiveEffect> activeEffects = new List<ActiveEffect>();
    private Phase phase;
    private TarotPreviewRig rig;
    private Canvas uiCanvas;
    private bool initialized, scheduleReady, ownsPause, radioWasActive, radioHidden, previewSession;
    private int lastClosedFrame = -1;
    private float oldTimeScale, age, nextRender, nextHoverSound;
    private CursorLockMode oldLock;
    private bool oldCursorVisible;
    private int hovered = -1, selected = -1;
    private Vector2 lastRootSize;
    private Vector3 contentBaseScale = Vector3.one;
    public bool IsOpen => phase!=Phase.Closed;
    public bool IsReadyForSchedule => initialized && scheduleReady && isActiveAndEnabled;
    public bool PreviewMode => previewMode;
    public event Action<TarotCardDefinition,bool> CardSelected; // bool = preview, never applies curse in preview mode
    public event Action<TarotCardDefinition> EffectActivated;
    public event Action<TarotCardDefinition> EffectEnded;
    public event Action<TarotCardDefinition, string, TarotOutcome> EffectNotice;
    public event Action RunReset;
    public int ActiveEffectCount => activeEffects.Count;
    public int SelectedCardCount => selectedHistory.Count;
    public TarotCardDefinition GetSelectedCard(int index)
    {
        return index >= 0 && index < selectedHistory.Count ? selectedHistory[index] : null;
    }
    public TarotCardDefinition GetActiveCard(int index)
    {
        return index >= 0 && index < activeEffects.Count ? activeEffects[index].card : null;
    }
    public bool TryGetActiveStatus(int index, out TarotCardDefinition card, out TarotStatus status)
    {
        card = null; status = default;
        if (index < 0 || index >= activeEffects.Count) return false;
        var e = activeEffects[index]; card = e.card;
        if (card == null) return false;
        if (e.runtime is ITarotStatusProvider provider) status = provider.Status;
        else status = new TarotStatus(TarotLifetime.Encounter, card.description);
        return true;
    }
    public void PublishNotice(TarotCardDefinition card, string message, TarotOutcome outcome)
    { try { EffectNotice?.Invoke(card, message, outcome); } catch (Exception ex) { Debug.LogException(ex, this); } }
    public void ResetRunState()
    {
        if (IsOpen || ownsPause) Close(false);
        EndAllEffects(); chosenIds.Clear(); selectedHistory.Clear();
        try { RunReset?.Invoke(); } catch (Exception ex) { Debug.LogException(ex, this); }
    }
    [ContextMenu("Draw LIVE Tarot (Play Mode)")]
    public void DrawLive()
    {
        if (!Application.isPlaying || previewMode) { Debug.LogWarning("Disable Preview Mode for a LIVE draw.", this); return; }
        var result = TryPresent(horde != null ? horde : HordeManager.Instance);
        if (result != PresentResult.Opened) Debug.LogWarning("Live Tarot: " + result, this);
    }
    public bool HasActiveEffect(string cardId)
    { foreach(var e in activeEffects) if(e.card!=null && e.card.cardId==cardId)return true;return false; }

    private void Awake()
    {
        if(horde==null)horde=HordeManager.Instance;
        initialized=ValidateUI();
        if(!initialized){Debug.LogError("Tarot: invalid UI references, layer or controller placement. Draws disabled.",this);return;}
        uiCanvas=menuRoot.GetComponentInParent<Canvas>(true);
        contentBaseScale=content.localScale;
        for(int i=0;i<3;i++){cards[i].Capture();int index=i;clickListeners[i]=()=>Choose(index);cards[i].button.onClick.AddListener(clickListeners[i]);}
        menuRoot.SetActive(false);
        scheduleReady=CountConfiguredCards() >= (RunChallenge.Fate ? 1 : 3);
        if(!scheduleReady)Debug.LogWarning("Tarot: fewer than three configured cards. Scheduled replacement is inactive. Assign effects or explicitly enable Preview Mode.",this);
    }
    private bool ValidateUI()
    {
        if(menuRoot==null || menuGroup==null || content==null || cards==null || cards.Length!=3 || heading==null || footer==null || eyebrow==null)return false;
        if(transform.IsChildOf(menuRoot.transform) || menuRoot.GetComponent<RectTransform>()==null || menuGroup.gameObject!=menuRoot || !content.IsChildOf(menuRoot.transform))return false;
        if(previewLayer<8 || previewLayer>31 || string.IsNullOrEmpty(LayerMask.LayerToName(previewLayer)))return false;
        for(int i=0;i<3;i++)if(cards[i]==null || !cards[i].IsValid || !cards[i].transform.IsChildOf(content) || (i>0&&cards[i]==cards[0]) || (i==2&&cards[i]==cards[1]))return false;
        return menuRoot.GetComponentInParent<Canvas>(true)!=null;
    }
    private bool Configured(TarotCardDefinition card) => ConfigurationRejection(card) == null;

    // Same predicates as v1.1, with a specific reason for each rejected asset.
    private string ConfigurationRejection(TarotCardDefinition card)
    {
        if (card == null) return "Missing card definition";
        if (!card.enabledForDraw) return "Enabled For Draw is off";
        if (string.IsNullOrWhiteSpace(card.cardId)) return "Missing card ID";
        if (!(card.drawWeight > 0f) || float.IsNaN(card.drawWeight) || float.IsInfinity(card.drawWeight))
            return "Draw Weight must be positive and finite";
        if (string.IsNullOrWhiteSpace(card.description)) return "Missing base description";
        if (!previewMode && card.effect == null) return "No gameplay effect assigned";
        if (!previewMode && card.effect is TarotDebugEffect) return "Debug effect is not eligible for live draws";
        if (!TarotPreviewRig.IsRenderOnly(card.previewPrefab))
            return "Missing/invalid render-only preview prefab";
        return null;
    }
    internal int CountConfiguredCards()
    {
        candidateIds.Clear();if(deck!=null)foreach(var c in deck)if(Configured(c))candidateIds.Add(c.cardId);
        int n=candidateIds.Count;candidateIds.Clear();return n;
    }
    private bool OtherModalActive()
    {
        if(Time.timeScale<=0f || IsModalOpen || lastClosedFrame==Time.frameCount)return true;
        if(modalBlockers!=null)foreach(var b in modalBlockers)if(b!=null && b.activeInHierarchy)return true;
        return false;
    }
    public PresentResult TryPresent(HordeManager manager)
    {
        if (manager != null && manager.BossEncounterStarted) return PresentResult.Busy; // includes manual LIVE draws
        string unavailable = !initialized ? "Director did not initialize. Check earlier Tarot UI validation errors." :
            !isActiveAndEnabled ? "Director is disabled or inactive" :
            manager == null ? "No HordeManager reference" :
            !manager.IsRunning ? "HordeManager.IsRunning is false" :
            uiCanvas == null ? "Selection Canvas missing" :
            !uiCanvas.isActiveAndEnabled ? "Selection Canvas is disabled or inactive" : null;
        if (unavailable != null)
        {
            Debug.LogWarning("Tarot unavailable: " + unavailable, this);
            return PresentResult.Unavailable;
        }
        if(IsOpen || OtherModalActive())return PresentResult.Busy;
        horde=manager;
        previewSession=previewMode;
        try
        {
            if(!DrawOffers())return PresentResult.Unavailable;
            rig=new TarotPreviewRig(previewLayer,previewOrigin,textureWidth,textureHeight,previewFill,hoverTilt);
            for(int i=0;i<3;i++)
            {
                cards[i].gameObject.SetActive(i < offerCount);
                if (i >= offerCount) continue;
                // The card definition owns all selection text and artwork.
                cards[i].Bind(offers[i],i);
                rig.Prepare(i,offers[i],cards[i].preview);
            }
            // Prepare all render resources before pausing. A bad prefab cannot strand the game.
            owner=this;phase=Phase.Reveal;age=0;nextRender=0;hovered=selected=-1;nextHoverSound=0;
            Array.Clear(dealt,0,3);Array.Clear(flipped,0,3);Array.Clear(revealed,0,3);Array.Clear(hoverAmount,0,3);
            for(int i=0;i<3;i++){poseYaw[i]=180f;posePitch[i]=poseLight[i]=0;}
            SavePause();
            eyebrow.text=previewSession?"PREVIEW  /  NO GAMEPLAY EFFECTS":"FATE INTERVENES";
            heading.text="CHOOSE YOUR DEMISE";heading.color=gold;
            footer.text="THE CARDS ARE BEING DEALT";
            menuRoot.transform.SetAsLastSibling();menuGroup.alpha=0;menuGroup.interactable=false;menuGroup.blocksRaycasts=true;
            menuRoot.SetActive(true);if(!menuRoot.activeInHierarchy)throw new InvalidOperationException("Tarot menu has an inactive ancestor.");
            Canvas.ForceUpdateCanvases();FitContent(true);
            // Never make a consequential choice with a clipped description.
            foreach(var c in cards)
            {
                if (!c.gameObject.activeSelf) continue;
                c.description.ForceMeshUpdate();
                if(c.description.isTextOverflowing)
                    throw new InvalidOperationException("Tarot description does not fit: "+c.title.text+". Shorten it or enlarge the Description rect.");
            }
            if(atmosphere!=null)atmosphere.Begin(gold,true,ambientEmbers,auraOpacity,emberOpacity,true);
            if(sealParticles!=null)sealParticles.Clear();
            if(revealParticles!=null)revealParticles.Clear();
            ClearSelection();Play(arrivalSound,arrivalVolume);
            return PresentResult.Opened;
        }
        catch(Exception ex){Debug.LogWarning("Tarot unavailable: selection setup failed: " + ex.Message,this);Debug.LogException(ex,this);Close(false);return PresentResult.Unavailable;}
    }
    private bool DrawOffers()
    {
        candidates.Clear();candidateIds.Clear();
        if (deck == null)
        {
            Debug.LogWarning("Tarot unavailable: Deck is null.", this);
            return false;
        }
        // A draw is infrequent. Keep this report local; no per-frame diagnostics.
        var report = new System.Text.StringBuilder();
        report.AppendLine("Tarot draw eligibility (" + (previewMode ? "preview" : "live") + "):");
        report.AppendLine("Allow Repeat When Exhausted: " + allowRepeatWhenExhausted);
        for (int i = 0; i < deck.Length; i++)
        {
            var c = deck[i];
            string name = c == null ? "<empty>" : c.displayName + " [" + c.cardId + "]";
            string reason = ConfigurationRejection(c);
            if (reason == null && candidateIds.Contains(c.cardId)) reason = "Duplicate eligible card ID";
            if (reason == null && !previewMode)
            {
                try
                {
                    if (HasActiveEffect(c.cardId)) reason = "Effect already active";
                    else if (!c.effect.CanOffer(new TarotEffectContext(horde,this,c)))
                        reason = c.effect.GetType().Name + ".CanOffer returned false (gameplay eligibility)";
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex,this);
                    reason = "Eligibility exception: " + ex.Message;
                }
            }
            report.Append("  [").Append(i).Append("] ").Append(name).Append(": ");
            if (reason != null)
            {
                report.AppendLine(reason);
                continue;
            }
            candidateIds.Add(c.cardId);candidates.Add(c);
            report.AppendLine(!previewMode && chosenIds.Contains(c.cardId) ?
                "Eligible, but previously selected (retired)" : "Eligible");
        }
        int beforeRetirement = candidates.Count;
        // Selected cards are retired, unselected offers may recur. Preview draws are not retired.
        if(!previewMode)
        {
            int unused=0;foreach(var c in candidates)if(!chosenIds.Contains(c.cardId))unused++;
            if(RunChallenge.Fate || unused>=3 || !allowRepeatWhenExhausted)
                candidates.RemoveAll(c=>chosenIds.Contains(c.cardId));
        }
        offerCount = RunChallenge.Fate ? Mathf.Min(3, candidates.Count) : 3;
        if (offerCount == 0) return false;
        if(candidates.Count < offerCount)
        {
            report.AppendLine("Eligible before retirement: " + beforeRetirement);
            report.AppendLine("Eligible after retirement: " + candidates.Count + " / 3 required");
            Debug.LogWarning(report.ToString(), this);
            candidates.Clear();candidateIds.Clear();return false;
        }
        for(int i=0;i<offerCount;i++)
        {
            bool preferFresh=false;
            if(!previewMode)foreach(var c in candidates)if(!chosenIds.Contains(c.cardId)){preferFresh=true;break;}
            double sum=0;int n=-1;
            for(int k=0;k<candidates.Count;k++)
            {
                var c=candidates[k];if(preferFresh && chosenIds.Contains(c.cardId))continue;
                sum+=DrawWeight(c,i);n=k;
            }
            double roll=random.NextDouble()*sum;
            for(int k=0;k<candidates.Count;k++)
            {
                var c=candidates[k];if(preferFresh && chosenIds.Contains(c.cardId))continue;
                roll-=DrawWeight(c,i);if(roll<0){n=k;break;}
            }
            offers[i]=candidates[n];candidates.RemoveAt(n);
        }
        for(int i=offerCount-1;i>0;i--){int j=random.Next(i+1);var swap=offers[i];offers[i]=offers[j];offers[j]=swap;}
        candidates.Clear();candidateIds.Clear();return true;
    }
    private double DrawWeight(TarotCardDefinition card,int chosenCount)
    {
        double weight = card.drawWeight;
        if (card.category != TarotCategory.Unspecified)
            for(int i=0;i<chosenCount;i++)
                if(offers[i].category == card.category) { weight *= Mathf.Clamp(repeatedCategoryWeight,.05f,1f); break; }
        return weight;
    }
    private void SavePause()
    {
        oldTimeScale=Time.timeScale;oldLock=Cursor.lockState;oldCursorVisible=Cursor.visible;ownsPause=true;
        Time.timeScale=0;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
        if(radioUI!=null && !transform.IsChildOf(radioUI.transform) && !menuRoot.transform.IsChildOf(radioUI.transform) && !radioUI.transform.IsChildOf(menuRoot.transform))
        {radioWasActive=radioUI.activeSelf;radioHidden=true;radioUI.SetActive(false);}
    }
    private void RestorePause()
    {
        if(!ownsPause)return;ownsPause=false;
        // Don't overwrite an external system that has already resumed the run.
        if(Time.timeScale==0f)Time.timeScale=oldTimeScale;
        Cursor.lockState=oldLock;Cursor.visible=oldCursorVisible;
        if(radioHidden && radioUI!=null)radioUI.SetActive(radioWasActive);radioHidden=false;
    }
    private static void ClearSelection(){if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);}
    private void Update()
    {
        if(!initialized)return;
        if(horde==null || !horde.IsRunning){if(IsOpen)Close(false);EndAllEffects();return;}
        if(IsOpen && (menuRoot==null || !menuRoot.activeInHierarchy || uiCanvas==null || !uiCanvas.isActiveAndEnabled || Time.timeScale>0f)){Close(false);return;}
        if(!IsOpen)
        {
            TickEffects(Time.deltaTime);
            if(previewMode && previewHotkey!=KeyCode.None && Input.GetKeyDown(previewHotkey))PreviewDraw();
            return;
        }
        float dt=Mathf.Min(.1f,Time.unscaledDeltaTime);age+=dt;FitContent(false);
        if(phase==Phase.Reveal)UpdateReveal();
        else if(phase==Phase.Ready)UpdateReady(dt);
        else if(phase==Phase.Seal)UpdateSeal();
        if(!IsOpen || rig==null)return;
        if(Time.unscaledTime>=nextRender)
        {
            nextRender=Time.unscaledTime+1f/Mathf.Clamp(previewRefreshHz,15,120);
            try{for(int i=0;i<offerCount;i++)rig.Pose(i,poseYaw[i],posePitch[i],poseLight[i]);}
            catch(Exception ex){Debug.LogException(ex,this);Close(false);}
        }
    }
    private void FitContent(bool force)
    {
        Vector2 size=((RectTransform)menuRoot.transform).rect.size;
        if(!force && size==lastRootSize)return;lastRootSize=size;
        Vector2 design=content.rect.size;
        if(design.x>0 && design.y>0)content.localScale=contentBaseScale*Mathf.Min(1f,Mathf.Min(size.x/design.x,size.y/design.y));
    }
    private static float OutCubic(float t){t=Mathf.Clamp01(t);return 1f-(1f-t)*(1f-t)*(1f-t);}
    private static float Smooth(float t){t=Mathf.Clamp01(t);return t*t*(3f-2f*t);}
    // Centre a short final hand using the spacing of the authored three-card layout.
    private Vector2 SlotPosition(int index)
    {
        var offset = (cards[2].RestPosition - cards[offerCount - 1].RestPosition) * .5f;
        return cards[index].RestPosition + offset;
    }

    private void UpdateReveal()
    {
        menuGroup.alpha=Smooth(age/.24f);
        float deal=Mathf.Max(.05f,dealDuration),flip=Mathf.Max(.05f,flipDuration);
        float flipStart=.12f+deal+2f*dealStagger+.05f;
        for(int i=0;i<offerCount;i++)
        {
            HUDTarotCard c=cards[i];float begin=.12f+i*dealStagger;
            float d=Mathf.Clamp01((age-begin)/deal),e=OutCubic(d);
            float f=Mathf.Clamp01((age-flipStart-i*flipStagger)/flip);
            if(!dealt[i] && age>=begin){dealt[i]=true;Play(dealSound,dealVolume);}
            if(!flipped[i] && f>=.5f){flipped[i]=true;Play(flipSound,flipVolume);}
            c.Rect.anchoredPosition=Vector2.Lerp(new Vector2(0,-255),SlotPosition(i),e);
            c.Rect.localScale=c.RestScale*Mathf.Lerp(.70f,1f,e);
            c.Rect.localRotation=Quaternion.Euler(0,0,(i-1)*11f*(1-e));
            c.group.alpha=Smooth(d/.45f);c.details.alpha=Smooth((f-.50f)/.50f);
            poseYaw[i]=180f*(1f-Smooth(f));posePitch[i]=0;poseLight[i]=Mathf.Sin(f*Mathf.PI);
            if(!revealed[i] && f>=.82f){revealed[i]=true;if(revealParticles!=null)revealParticles.Emit(c.preview.rectTransform,true);}
        }
        if(age<flipStart+2*flipStagger+flip)return;
        phase=Phase.Ready;age=0;nextRender=0;menuGroup.alpha=1;menuGroup.interactable=true;
        for(int i=0;i<offerCount;i++){cards[i].group.alpha=cards[i].details.alpha=1;cards[i].SetInput(true);poseYaw[i]=posePitch[i]=poseLight[i]=0;}
        footer.text="ONE FATE MUST BE CHOSEN";
        ClearSelection();
    }
    private void UpdateReady(float dt)
    {
        Camera eventCamera=uiCanvas.renderMode==RenderMode.ScreenSpaceOverlay?null:uiCanvas.worldCamera;
        Vector2 mouse=Input.mousePosition;int hit=-1;
        if (GamepadInput.Active && EventSystem.current != null)
        {
            var selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null) cards[0].button.Select();
            for (int i = 0; i < offerCount; i++)
                if (EventSystem.current.currentSelectedGameObject == cards[i].button.gameObject) hit = i;
        }
        else
        {
            for(int i=0;i<offerCount;i++)if(RectTransformUtility.RectangleContainsScreenPoint(cards[i].Rect,mouse,eventCamera)){hit=i;break;}
        }
        if(hit!=hovered)
        {
            hovered=hit;
            for(int i=0;i<offerCount;i++)cards[i].SetHighlight(i==hovered);
            if(hit>=0 && Time.unscaledTime>=nextHoverSound){nextHoverSound=Time.unscaledTime+.08f;Play(hoverSound,hoverVolume);}
        }
        float k=1f-Mathf.Exp(-16f*dt);
        for(int i=0;i<offerCount;i++)
        {
            var c=cards[i];bool focus=i==hovered;Vector2 p=Vector2.zero;
            if(focus && !GamepadInput.Active && RectTransformUtility.ScreenPointToLocalPointInRectangle(c.Rect,mouse,eventCamera,out Vector2 local))
                p=new Vector2(Mathf.Clamp(local.x/Mathf.Max(1f,c.Rect.rect.width*.5f),-1f,1f),Mathf.Clamp(local.y/Mathf.Max(1f,c.Rect.rect.height*.5f),-1f,1f));
            hoverAmount[i]=Mathf.Lerp(hoverAmount[i],focus?1f:0f,k);
            poseYaw[i]=Mathf.Lerp(poseYaw[i],-p.x*hoverTilt,k);posePitch[i]=Mathf.Lerp(posePitch[i],p.y*hoverTilt,k);poseLight[i]=Mathf.Lerp(poseLight[i],p.x,k);
            c.Rect.localScale=c.RestScale*(1f+hoverLiftScale*hoverAmount[i]);
            c.Rect.anchoredPosition=SlotPosition(i)+Vector2.up*(10f*hoverAmount[i]);
        }
    }
    private void Choose(int index)
    {
        if(phase!=Phase.Ready || index<0 || index>=offerCount || offers[index]==null)return;
        selected=index;phase=Phase.Seal;age=0;
        menuGroup.interactable=false;foreach(var c in cards)c.SetInput(false);ClearSelection();
        cards[index].transform.SetAsLastSibling();cards[index].SetSealed();heading.text="FATE SEALED";heading.color=sealColor;
        footer.text=(string.IsNullOrWhiteSpace(offers[index].displayName)?offers[index].cardId:offers[index].displayName).ToUpperInvariant();
        if(atmosphere!=null)atmosphere.Shockwave(cards[index].preview.rectTransform,Mathf.Max(.15f,sealDuration),shockwaveOpacity,sealColor);
        if(sealParticles!=null)sealParticles.Emit(cards[index].preview.rectTransform,true);
        Play(sealSound,sealVolume);
    }
    private void UpdateSeal()
    {
        float t=Mathf.Clamp01(age/Mathf.Max(.15f,sealDuration));
        for(int i=0;i<offerCount;i++)
        {
            var c=cards[i];bool pick=i==selected;
            if(pick)
            {
                float compression=1f-.045f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/.18f));
                float punch=sealPunch*Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.12f)/.55f));
                c.Rect.localScale=c.RestScale*(compression+punch+hoverLiftScale*hoverAmount[i]*(1-t));
                c.Rect.anchoredPosition=Vector2.Lerp(SlotPosition(i)+Vector2.up*(10f*hoverAmount[i]),new Vector2(0,SlotPosition(i).y+14f),Smooth(t*.95f));
                poseYaw[i]=Mathf.Lerp(poseYaw[i],0,.25f);posePitch[i]=Mathf.Lerp(posePitch[i],0,.25f);poseLight[i]=Mathf.Sin(t*Mathf.PI);
            }
            else
            {
                c.group.alpha=1f-OutCubic(t/.65f);c.Rect.localScale=c.RestScale*Mathf.Lerp(1f,.88f,t);
                c.Rect.anchoredPosition=SlotPosition(i)+new Vector2(Mathf.Sign(SlotPosition(i).x)*30f,-40f)*t;
            }
        }
        menuGroup.alpha=1f-Smooth((t-.65f)/.35f);
        if(t>=1f)Close(true);
    }
    /// <summary>Call BEFORE an external game-over/scene-transition modal takes ownership of pause.
    /// Cancels the uncommitted encounter and releases the tarot pause first.
    /// </summary>
    public void CancelEncounter(){if(IsOpen)Close(false);}
    private void Close(bool commit)
    {
        TarotCardDefinition card=commit && selected>=0 && selected<3?offers[selected]:null;
        bool wasPreview=previewSession;
        phase=Phase.Closed;selected=hovered=-1;lastClosedFrame=Time.frameCount;
        if(atmosphere!=null)atmosphere.Stop();if(sealParticles!=null)sealParticles.Clear();if(revealParticles!=null)revealParticles.Clear();
        if(rig!=null){rig.Dispose();rig=null;}
        if(cards!=null)foreach(var c in cards)if(c!=null && c.IsValid)c.ResetVisual();
        if(menuGroup!=null){menuGroup.alpha=0;menuGroup.interactable=false;menuGroup.blocksRaycasts=false;}
        if(menuRoot!=null && !transform.IsChildOf(menuRoot.transform))menuRoot.SetActive(false);
        if(owner==this)owner=null;
        if(ownsPause)ClearSelection();RestorePause();
        Array.Clear(offers,0,offers.Length);
        // Dispatch only after UI/pause cleanup, including if an effect opens another modal or ends the run.
        if(card==null || horde==null || !horde.IsRunning)return;
        if(wasPreview){NotifySelection(card,true);return;}
        try
        {
            var context=new TarotEffectContext(horde,this,card);
            if(card.effect==null || !card.effect.CanOffer(context))throw new InvalidOperationException("Selected tarot effect no longer eligible: "+card.cardId);
            ITarotEffectRuntime runtime=card.effect.Activate(context);
            chosenIds.Add(card.cardId);
            if(runtime!=null)
            {
                if(isActiveAndEnabled && horde!=null && horde.IsRunning)activeEffects.Add(new ActiveEffect{card=card,runtime=runtime});
                else runtime.End();
            }
        }
        catch(Exception ex){Debug.LogError("Tarot effect failed; menu closed safely. Effect implementation must roll back its own partial changes.",this);Debug.LogException(ex,this);return;}
        // Preview, cancelled and failed activations never reach this point.
        // Do not repopulate history if activation itself stopped/reset the run.
        if(horde!=null && horde.IsRunning)selectedHistory.Add(card);
        NotifySelection(card,false);Notify(EffectActivated,card);
    }
    private void NotifySelection(TarotCardDefinition card,bool preview)
    {try{CardSelected?.Invoke(card,preview);}catch(Exception ex){Debug.LogException(ex,this);}}
    private void Notify(Action<TarotCardDefinition> handler,TarotCardDefinition card)
    {try{handler?.Invoke(card);}catch(Exception ex){Debug.LogException(ex,this);}}
    private void TickEffects(float dt)
    {
        if(dt<=0f)return;
        for(int i=activeEffects.Count-1;i>=0;i--)
        {
            if(i>=activeEffects.Count)continue;var e=activeEffects[i];bool keep=false;
            try{keep=e.runtime.Tick(dt);}catch(Exception ex){Debug.LogException(ex,this);}
            // Effect may have disabled the director or ended the run during Tick.
            int current=activeEffects.IndexOf(e);if(current>=0 && (!keep || horde==null || !horde.IsRunning))EndEffect(current);
        }
    }
    private void EndEffect(int index)
    {
        var e=activeEffects[index];activeEffects.RemoveAt(index);
        try{e.runtime.End();}catch(Exception ex){Debug.LogException(ex,this);}Notify(EffectEnded,e.card);
    }
    private void EndAllEffects(){while(activeEffects.Count>0)EndEffect(activeEffects.Count-1);}
    private static void Play(AudioClip clip,float volume){if(clip!=null && volume>0f)AudioManager.Play2D(clip,Mathf.Clamp01(volume));}
    [ContextMenu("Preview Tarot Draw (Play Mode)")]
    public void PreviewDraw()
    {
        if(!Application.isPlaying || !previewMode){Debug.LogWarning("Tarot: enable Preview Mode before testing.",this);return;}
        if(horde==null)horde=HordeManager.Instance;
        var result=TryPresent(horde);if(result!=PresentResult.Opened)Debug.LogWarning("Tarot preview: "+result+". Check deck, model assets, run and other menus.",this);
    }
    private void OnDisable(){if(IsOpen || ownsPause || rig!=null)Close(false);EndAllEffects();}
    private void OnDestroy()
    {
        if(owner==this)owner=null;
        if(cards!=null)for(int i=0;i<Mathf.Min(3,cards.Length);i++)
            if(cards[i]!=null && cards[i].button!=null && clickListeners[i]!=null)cards[i].button.onClick.RemoveListener(clickListeners[i]);
    }
}
