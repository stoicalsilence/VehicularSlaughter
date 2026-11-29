#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Upgrades the installed v1.0 scene and card assets without rebuilding the 3D selection UI.</summary>
public sealed class TarotGameplayInstaller : EditorWindow
{
    private TarotEncounterDirector director;
    private Canvas canvas;
    private TMP_FontAsset font;
    private bool repeatFallback=true;
    [MenuItem("Tools/HUD Library/Upgrade Tarot Gameplay v1.1")]
    private static void Open()
    {
        var window=GetWindow<TarotGameplayInstaller>("Tarot Gameplay");window.minSize=new Vector2(410,320);
        window.director=FindObjectOfType<TarotEncounterDirector>();
        if(window.director!=null)
        {
            var so=new SerializedObject(window.director);
            var menu=so.FindProperty("menuRoot").objectReferenceValue as GameObject;
            if(menu!=null)window.canvas=menu.GetComponentInParent<Canvas>(true);
            var heading=so.FindProperty("heading").objectReferenceValue as TextMeshProUGUI;
            if(heading!=null)window.font=heading.font;
        }
        if(window.font==null)window.font=TMP_Settings.defaultFontAsset;
    }
    private void OnGUI()
    {
        EditorGUILayout.LabelField("Tarot v1.1 — Gameplay Foundation",EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Connects five effect assets, including optional Emperor, and creates the compact in-run HUD. Keeps the existing 3D menu, card art and HordeManager schedule. Preview Mode is enabled for safe testing.",MessageType.Info);
        director=(TarotEncounterDirector)EditorGUILayout.ObjectField("Tarot Director",director,typeof(TarotEncounterDirector),true);
        canvas=(Canvas)EditorGUILayout.ObjectField("Gameplay Canvas",canvas,typeof(Canvas),true);
        font=(TMP_FontAsset)EditorGUILayout.ObjectField("HUD Font",font,typeof(TMP_FontAsset),false);
        repeatFallback=EditorGUILayout.Toggle("Allow retired-card fallback",repeatFallback);
        EditorGUILayout.HelpBox("A small deck can run out of three valid offers. Fallback only reuses inactive retired cards if necessary. Unimplemented cards are never offered in live mode. Assign Judgement art and an optional Emperor boss after installing.",MessageType.Warning);
        using(new EditorGUI.DisabledScope(director==null||canvas==null||font==null||EditorApplication.isPlayingOrWillChangePlaymode))
            if(GUILayout.Button("Install gameplay effects and active HUD",GUILayout.Height(32)))Build();
    }
    private const string RootPath="Assets/TarotGenerated";
    private const string EffectPath=RootPath+"/Effects";
    private void Build()
    {
        if(!director.gameObject.scene.IsValid()||!canvas.gameObject.scene.IsValid())
        {Debug.LogError("Select scene objects, not prefab assets.");return;}
        var so=new SerializedObject(director);
        var modal=so.FindProperty("menuRoot").objectReferenceValue as GameObject;
        if(modal!=null && canvas.transform.IsChildOf(modal.transform))
        {Debug.LogError("The gameplay HUD must not be a child of the Tarot modal.");return;}
        if(!AssetDatabase.IsValidFolder(RootPath))AssetDatabase.CreateFolder("Assets","TarotGenerated");
        if(!AssetDatabase.IsValidFolder(EffectPath))AssetDatabase.CreateFolder(RootPath,"Effects");
        Undo.IncrementCurrentGroup();int undo=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Install Tarot gameplay v1.1");
        try
        {
            var deckProp=so.FindProperty("deck");var deck=new List<TarotCardDefinition>();
            for(int i=0;i<deckProp.arraySize;i++)
            {
                var card=deckProp.GetArrayElementAtIndex(i).objectReferenceValue as TarotCardDefinition;
                if(card!=null)deck.Add(card);
            }
            Connect<TarotDeathEffect>(deck,"death","DEATH","XIII",TarotCategory.Resources,"IMMEDIATE","Reduce current player health and vehicle durability to 1. One second of protection.");
            Connect<TarotEmpressEffect>(deck,"empress","THE EMPRESS","III",TarotCategory.Combat,"REST OF RUN","Elite spawn chance +15 percentage points for the rest of the run. Normal loot retained.");
            Connect<TarotChariotEffect>(deck,"chariot","THE CHARIOT","VII",TarotCategory.Mobility,"RECURRING / REST OF RUN","Fast pursuit squads arrive repeatedly. Only one squad at a time.");
            Connect<TarotJudgementEffect>(deck,"judgement","JUDGEMENT","XX",TarotCategory.Objective,"TIMED TRIAL","Meet the kill quota before the deadline or face empowered hunters.");
            Connect<TarotEmperorEffect>(deck,"emperor","THE EMPEROR","IV",TarotCategory.Combat,"BOSS ENCOUNTER","Summon a powerful boss. It hunts you until destroyed.");
            Undo.RecordObject(director,"Connect Tarot effects");
            so.Update();deckProp=so.FindProperty("deck");deckProp.arraySize=deck.Count;
            for(int i=0;i<deck.Count;i++)deckProp.GetArrayElementAtIndex(i).objectReferenceValue=deck[i];
            so.FindProperty("allowRepeatWhenExhausted").boolValue=repeatFallback;
            so.FindProperty("previewMode").boolValue=true;
            so.ApplyModifiedProperties();EditorUtility.SetDirty(director);
            BuildHud();AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            if(canvas.gameObject.scene!=director.gameObject.scene)EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            Debug.Log("Tarot gameplay v1.1 installed. Assign 2D HUD art; enable Judgement once its correct card model is assigned. Optional Emperor requires a registered boss prefab. Disable Preview Mode for live effects.",director);
        }
        catch(Exception ex){Undo.RevertAllDownToGroup(undo);Debug.LogException(ex);Debug.LogWarning("Tarot scene changes were rolled back. Newly generated assets are retained.");}
        finally{Undo.CollapseUndoOperations(undo);}
    }
    private void Connect<T>(List<TarotCardDefinition> deck,string id,string title,string numeral,TarotCategory category,string label,string description) where T:TarotEffect
    {
        TarotCardDefinition card=deck.Find(c=>string.Equals(c.cardId,id,StringComparison.OrdinalIgnoreCase));
        if(card==null)
        {
            string cardPath=RootPath+"/Tarot_"+id+".asset";
            card=AssetDatabase.LoadAssetAtPath<TarotCardDefinition>(cardPath);
            if(card==null)
            {
                card=CreateInstance<TarotCardDefinition>();card.cardId=id;card.displayName=title;card.numeral=numeral;
                // A brand new asset is not enabled until its actual card artwork is configured.
                card.enabledForDraw=false;
                AssetDatabase.CreateAsset(card,cardPath);
            }
            deck.Add(card);
        }
        if(card.effect!=null && !(card.effect is T) && !(card.effect is TarotDebugEffect))
        {Debug.LogWarning("Tarot: retained custom effect on "+card.cardId,card);return;}
        T effect=card.effect as T;
        if(effect==null)
        {
            string path=EffectPath+"/Effect_"+id+".asset";
            effect=AssetDatabase.LoadAssetAtPath<T>(path);
            if(effect==null){effect=CreateInstance<T>();AssetDatabase.CreateAsset(effect,path);}
        }
        Undo.RecordObject(card,"Connect Tarot effect");card.effect=effect;card.category=category;
        card.consequenceType=label;card.description=description;EditorUtility.SetDirty(card);
    }
    private void BuildHud()
    {
        Transform found=canvas.transform.Find("TacticalTarotStatusHUD");
        HUDTarotStatus hud;
        if(found!=null)
        {
            hud=found.GetComponent<HUDTarotStatus>();
            if(hud==null)throw new InvalidOperationException("TacticalTarotStatusHUD exists but has no HUDTarotStatus. Rename the conflicting object.");
        }
        else
        {
            var go=new GameObject("TacticalTarotStatusHUD",typeof(RectTransform));go.layer=canvas.gameObject.layer;
            Undo.RegisterCreatedObjectUndo(go,"Create Tarot status HUD");Undo.SetTransformParent(go.transform,canvas.transform,"Parent Tarot HUD");
            var rect=(RectTransform)go.transform;rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one;
            rect.sizeDelta=new Vector2(336,540);rect.anchoredPosition=new Vector2(-24,-230);rect.localScale=Vector3.one;rect.localRotation=Quaternion.identity;
            // Isolate timer redraws from the rest of the combat HUD. No raycaster required.
            Undo.AddComponent<Canvas>(go);Undo.AddComponent<CanvasGroup>(go);
            hud=Undo.AddComponent<HUDTarotStatus>(go);
            var fx=new GameObject("GoldParticles",typeof(RectTransform),typeof(CanvasRenderer));fx.layer=go.layer;
            Undo.RegisterCreatedObjectUndo(fx,"Create Tarot particles");Undo.SetTransformParent(fx.transform,go.transform,"Parent Tarot particles");
            var fr=(RectTransform)fx.transform;fr.anchorMin=Vector2.zero;fr.anchorMax=Vector2.one;fr.offsetMin=fr.offsetMax=Vector2.zero;fr.localScale=Vector3.one;
            var burst=Undo.AddComponent<HUDParticleBurst>(fx);burst.raycastTarget=false;
            var ps=new SerializedObject(burst);
            ps.FindProperty("particlesPerBurst").intValue=24;ps.FindProperty("particleSize").floatValue=3.8f;
            ps.FindProperty("lifetime").floatValue=.65f;ps.FindProperty("riseSpeed").floatValue=100f;
            ps.FindProperty("primaryColor").colorValue=new Color32(213,195,154,255);ps.FindProperty("secondaryColor").colorValue=new Color32(229,161,116,255);ps.FindProperty("highlightColor").colorValue=new Color32(255,244,218,255);ps.ApplyModifiedProperties();
            var hs=new SerializedObject(hud);hs.FindProperty("particles").objectReferenceValue=burst;hs.ApplyModifiedProperties();
        }
        Undo.RecordObject(hud,"Connect Tarot HUD");var hso=new SerializedObject(hud);
        hso.FindProperty("director").objectReferenceValue=director;hso.FindProperty("font").objectReferenceValue=font;
        hso.ApplyModifiedProperties();EditorUtility.SetDirty(hud);
    }
}
#endif
