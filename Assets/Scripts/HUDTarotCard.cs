using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class HUDTarotCard : MonoBehaviour
{
    public Button button;
    public CanvasGroup group, details;
    public RawImage preview;
    public HUDPanel captionFrame;
    public TextMeshProUGUI title, numeral, consequence, description, keyHint;
    public RectTransform Rect => (RectTransform)transform;
    public Vector2 RestPosition { get; private set; }
    public Vector3 RestScale { get; private set; }
    private bool captured, highlighted;
    private Color rimBase, fillBase, accentBase;
    private float thicknessBase;
    public bool IsValid => button!=null && group!=null && details!=null && preview!=null && captionFrame!=null && title!=null && consequence!=null && description!=null;
    public void Capture()
    {
        if(captured)return;captured=true;RestPosition=Rect.anchoredPosition;RestScale=Rect.localScale;
        rimBase=captionFrame.borderColor;fillBase=captionFrame.fillColor;accentBase=captionFrame.accentColor;thicknessBase=captionFrame.borderThickness;
        var nav=button.navigation;nav.mode=Navigation.Mode.Horizontal;button.navigation=nav;
        button.transition=Selectable.Transition.None;
    }
    public void Bind(TarotCardDefinition card,int index)
    {
        Capture();title.text=string.IsNullOrWhiteSpace(card.displayName)?card.name:card.displayName;
        // The numeral is already part of the finished card model.
        if(numeral!=null) { numeral.text=string.Empty; numeral.gameObject.SetActive(false); }
        consequence.text=card.consequenceType;
        consequence.gameObject.SetActive(!string.IsNullOrWhiteSpace(card.consequenceType));
        description.text=card.description;
        if(keyHint!=null) { keyHint.text=string.Empty; keyHint.gameObject.SetActive(false); }
        Rect.anchoredPosition=RestPosition;Rect.localScale=RestScale;Rect.localRotation=Quaternion.identity;
        group.alpha=0;details.alpha=0;SetInput(false);SetHighlight(false,true);
    }
    public void SetInput(bool value){button.interactable=value;group.interactable=value;group.blocksRaycasts=value;}
    public void SetHighlight(bool value,bool force=false)
    {
        if(!force && highlighted==value)return;highlighted=value;
        captionFrame.borderColor=value?(Color)new Color32(234,216,171,255):rimBase;
        captionFrame.fillColor=value?Color.Lerp(fillBase,new Color32(92,75,42,255),.3f):fillBase;
        captionFrame.accentColor=value?(Color)new Color32(234,216,171,255):accentBase;
        captionFrame.borderThickness=value?thicknessBase+1f:thicknessBase;captionFrame.Refresh();
    }
    public void SetSealed()
    {
        captionFrame.borderColor=new Color32(255,230,174,255);captionFrame.accentColor=captionFrame.borderColor;
        captionFrame.fillColor=Color.Lerp(fillBase,new Color32(117,76,45,255),.4f);
        captionFrame.borderThickness=thicknessBase+1.6f;captionFrame.Refresh();
    }
    public void ResetVisual()
    {
        if(!captured)return;Rect.anchoredPosition=RestPosition;Rect.localScale=RestScale;Rect.localRotation=Quaternion.identity;
        group.alpha=0;details.alpha=0;SetInput(false);SetHighlight(false,true);
    }
}
