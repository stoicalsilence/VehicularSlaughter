using System;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class TarotHUDInstaller : EditorWindow
{
    private HordeManager horde;
    private Canvas canvas;
    private TMP_FontAsset font;
    private GameObject commonMesh;
    private GameObject radio;
    private int layer=30;
    private static readonly Color Gold=new Color32(213,195,154,255), Ivory=new Color32(235,226,205,255), Muted=new Color32(168,155,128,255), Crimson=new Color32(225,143,130,255);
    [MenuItem("Tools/HUD Library/Build Tarot Encounter HUD")]
    private static void Open()=>GetWindow<TarotHUDInstaller>("Tarot Encounter");
    private void OnGUI()
    {
        EditorGUILayout.LabelField("Choose Your Demise",EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Builds the modal UI and draft card assets. The prototype is safe: Preview Mode is enabled, scheduled swarm replacement remains OFF. Assign actual card art in the generated deck.",MessageType.Info);
        horde=(HordeManager)EditorGUILayout.ObjectField("Horde Manager",horde,typeof(HordeManager),true);
        canvas=(Canvas)EditorGUILayout.ObjectField("Gameplay Canvas",canvas,typeof(Canvas),true);
        font=(TMP_FontAsset)EditorGUILayout.ObjectField("HUD Font",font,typeof(TMP_FontAsset),false);
        commonMesh=(GameObject)EditorGUILayout.ObjectField("Optional shared card mesh",commonMesh,typeof(GameObject),false);
        radio=(GameObject)EditorGUILayout.ObjectField("Optional radio prompt",radio,typeof(GameObject),true);
        layer=EditorGUILayout.LayerField("Dedicated preview layer",layer);
        EditorGUILayout.HelpBox("Create a named user layer (e.g. TarotPreview) in Project Settings > Tags and Layers. Exclude it from every gameplay camera's culling mask. Use render-only FBX/prefab assets; no gameplay scripts or colliders.",MessageType.Warning);
        using(new EditorGUI.DisabledScope(horde==null||canvas==null||font==null||layer<8||string.IsNullOrEmpty(LayerMask.LayerToName(layer))||EditorApplication.isPlayingOrWillChangePlaymode))
            if(GUILayout.Button("Build and connect Tarot HUD",GUILayout.Height(32)))Build();
    }
    private void Build()
    {
        if(EditorUtility.IsPersistent(horde)||EditorUtility.IsPersistent(canvas)||horde.gameObject.scene!=canvas.gameObject.scene)
        {EditorUtility.DisplayDialog("Tarot HUD","Select a HordeManager and Canvas in the same scene.","OK");return;}
        var hs=new SerializedObject(horde);
        if(hs.FindProperty("tarotDirector")==null||hs.FindProperty("replaceSwarmsWithTarot")==null)
        {EditorUtility.DisplayDialog("Tarot HUD","Install the supplied HordeManager patch first.","OK");return;}
        if(hs.FindProperty("tarotDirector").objectReferenceValue!=null||horde.GetComponent<TarotEncounterDirector>()!=null||canvas.transform.Find("TacticalTarotHUD")!=null)
        {EditorUtility.DisplayDialog("Tarot HUD","A Tarot HUD is already installed. No duplicate created.","OK");return;}
        if(commonMesh!=null && !IsMeshAsset(commonMesh)){EditorUtility.DisplayDialog("Tarot HUD","The shared model must be a render-only prefab or FBX asset.","OK");return;}
        Undo.IncrementCurrentGroup();int undo=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Build Tarot HUD");
        try
        {
            var director=Undo.AddComponent<TarotEncounterDirector>(horde.gameObject);
            var root=Node("TacticalTarotHUD",canvas.transform);Stretch(root);root.SetAsLastSibling();
            var bg=Graphic<Image>(root);bg.color=new Color32(12,13,12,222);bg.raycastTarget=true;
            var menu=Undo.AddComponent<CanvasGroup>(root.gameObject);
            var atm=Node("FateAtmosphere",root);Stretch(atm);var atmosphere=Graphic<HUDTarotAtmosphere>(atm);
            var content=Node("Content",root);Place(content,1500,960,0,0);
            var eyebrow=Label(content,"Eyebrow","FATE INTERVENES",1400,36,0,449,23,Muted,true);eyebrow.characterSpacing=6;
            var heading=Label(content,"Heading","CHOOSE YOUR DEMISE",1440,76,0,397,59,Ivory,true);heading.characterSpacing=2;
            heading.enableAutoSizing=true;heading.fontSizeMin=36;heading.fontSizeMax=59;
            var divider=Node("HeaderDivider",content);Place(divider,990,2,0,350);Graphic<Image>(divider).color=new Color32(168,155,128,140);
            var cards=new HUDTarotCard[3];for(int i=0;i<3;i++)cards[i]=BuildCard(content,i);
            var footer=Label(content,"Footer","ONE FATE MUST BE CHOSEN  /  CLICK OR PRESS 1–3",1400,45,0,-445,23,Gold,true);footer.characterSpacing=1.5f;
            var fx=Node("SealParticles",root);Stretch(fx);var particles=Graphic<HUDParticleBurst>(fx);var ps=new SerializedObject(particles);
            SetInt(ps,"particlesPerBurst",52);SetFloat(ps,"lifetime",.7f);SetFloat(ps,"riseSpeed",150f);SetFloat(ps,"horizontalSpeed",155f);SetFloat(ps,"particleSize",5f);
            SetColor(ps,"primaryColor",Gold);SetColor(ps,"secondaryColor",Crimson);SetColor(ps,"highlightColor",Ivory);ps.ApplyModifiedProperties();
            var revealNode=Node("RevealDust",root);Stretch(revealNode);var reveal=Graphic<HUDParticleBurst>(revealNode);var rs=new SerializedObject(reveal);
            SetInt(rs,"particlesPerBurst",12);SetFloat(rs,"lifetime",.50f);SetFloat(rs,"riseSpeed",75f);SetFloat(rs,"horizontalSpeed",70f);SetFloat(rs,"particleSize",3.4f);
            SetColor(rs,"primaryColor",Gold);SetColor(rs,"secondaryColor",Muted);SetColor(rs,"highlightColor",Ivory);rs.ApplyModifiedProperties();
            // Confirmation dust is the frontmost non-interactive graphic.
            fx.SetAsLastSibling();
            var deck=GetOrCreateDraftDeck();
            var so=new SerializedObject(director);Ref(so,"horde",horde);Ref(so,"fallbackCardPrefab",commonMesh);Ref(so,"radioUI",radio);
            Ref(so,"menuRoot",root.gameObject);Ref(so,"menuGroup",menu);Ref(so,"content",content);Ref(so,"eyebrow",eyebrow);Ref(so,"heading",heading);Ref(so,"footer",footer);Ref(so,"atmosphere",atmosphere);Ref(so,"sealParticles",particles);Ref(so,"revealParticles",reveal);
            so.FindProperty("previewLayer").intValue=layer;so.FindProperty("previewMode").boolValue=true;
            var arr=so.FindProperty("cards");arr.arraySize=3;for(int i=0;i<3;i++)arr.GetArrayElementAtIndex(i).objectReferenceValue=cards[i];
            arr=so.FindProperty("deck");arr.arraySize=deck.Length;for(int i=0;i<deck.Length;i++)arr.GetArrayElementAtIndex(i).objectReferenceValue=deck[i];
            // Optional audio bundled in the package: resolve by exact asset name/path, no user asset replacement.
            foreach(var pair in new[]{new[]{"arrivalSound","Tarot_Arrival"},new[]{"dealSound","Tarot_Deal"},new[]{"flipSound","Tarot_Flip"},new[]{"hoverSound","Tarot_Hover"},new[]{"sealSound","Tarot_Seal"}})
            {
                foreach(string guid in AssetDatabase.FindAssets(pair[1]+" t:AudioClip"))
                {string path=AssetDatabase.GUIDToAssetPath(guid);if(System.IO.Path.GetFileNameWithoutExtension(path)==pair[1]){Ref(so,pair[0],AssetDatabase.LoadAssetAtPath<AudioClip>(path));break;}}
            }
            so.ApplyModifiedProperties();PrefabUtility.RecordPrefabInstancePropertyModifications(director);
            hs.Update();Ref(hs,"tarotDirector",director);hs.FindProperty("replaceSwarmsWithTarot").boolValue=false;hs.ApplyModifiedProperties();PrefabUtility.RecordPrefabInstancePropertyModifications(horde);
            root.gameObject.SetActive(false);EditorSceneManager.MarkSceneDirty(horde.gameObject.scene);Undo.CollapseUndoOperations(undo);Selection.activeGameObject=horde.gameObject;
            EditorUtility.DisplayDialog("Tarot HUD","Installed. Assign card models/materials in Assets/TarotGenerated, exclude the preview layer from gameplay cameras, and save. In Play Mode use the director's context menu: Preview Tarot Draw. Swarms are unchanged until you explicitly enable replacement.","OK");
        }
        catch(Exception ex){Undo.RevertAllDownToGroup(undo);Debug.LogException(ex);EditorUtility.DisplayDialog("Tarot HUD","Scene installation rolled back. Any generated card assets are retained: "+ex.Message,"OK");}
    }
    private static bool IsMeshAsset(GameObject prefab)
    {
        if(!EditorUtility.IsPersistent(prefab))return false;
        foreach(Component c in prefab.GetComponentsInChildren<Component>(true))if(c==null||(!(c is Transform)&&!(c is MeshFilter)&&!(c is MeshRenderer)))return false;
        return prefab.GetComponentInChildren<MeshRenderer>(true)!=null;
    }
    private HUDTarotCard BuildCard(RectTransform content,int index)
    {
        var r=Node("Card"+(index+1),content);Place(r,408,720,(index-1)*445,-25);
        var surface=Graphic<Image>(r);surface.color=new Color(0,0,0,.001f);surface.raycastTarget=true;
        var button=Undo.AddComponent<Button>(r.gameObject);button.targetGraphic=surface;button.transition=Selectable.Transition.None;var nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;
        var c=Undo.AddComponent<HUDTarotCard>(r.gameObject);c.button=button;c.group=Undo.AddComponent<CanvasGroup>(r.gameObject);
        var preview=Node("3D Card",r);Place(preview,326,489,0,112);c.preview=Graphic<RawImage>(preview);
        var detail=Node("Details",r);Place(detail,398,208,0,-234);c.details=Undo.AddComponent<CanvasGroup>(detail.gameObject);
        var frame=Graphic<HUDPanel>(detail);frame.fillColor=new Color32(20,21,19,238);frame.borderColor=new Color32(115,106,84,255);frame.accentColor=new Color32(177,159,115,255);
        frame.topLeft=frame.topRight=frame.bottomLeft=frame.bottomRight=14;frame.borderThickness=1;frame.accentLength=25;frame.accents=HUDPanel.CornerAccents.TopLeft|HUDPanel.CornerAccents.BottomRight;frame.Refresh();c.captionFrame=frame;
        c.numeral=Label(detail,"Numeral","XVI",50,30,-164,80,20,Muted,true);
        c.keyHint=Label(detail,"Key",(index+1).ToString(),38,28,165,80,19,Muted,true);
        c.title=Label(detail,"CardTitle","THE TOWER",280,45,0,65,30,Ivory,true);c.title.enableAutoSizing=true;c.title.fontSizeMin=20;c.title.fontSizeMax=30;
        c.consequence=Label(detail,"ConsequenceType","TIMED TRIAL",365,30,0,28,19,Crimson,true);c.consequence.characterSpacing=1;
        var line=Node("Divider",detail);Place(line,340,1,0,8);Graphic<Image>(line).color=new Color32(115,106,84,140);
        c.description=Label(detail,"Description","Destroy 3 generators within 80 seconds.",360,98,0,-48,25,Ivory,false);c.description.enableAutoSizing=true;c.description.fontSizeMin=17;c.description.fontSizeMax=25;c.description.overflowMode=TextOverflowModes.Truncate;c.description.richText=true;
        return c;
    }
    private TarotCardDefinition[] GetOrCreateDraftDeck()
    {
        const string folder="Assets/TarotGenerated";if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder("Assets","TarotGenerated");
        string[][] drafts={
            new[]{"tower","THE TOWER","XVI","TIMED TRIAL","Destroy 3 generators within 80 seconds. Failure consequence undecided."},
            new[]{"empress","THE EMPRESS","III","25 SECOND CURSE","Newly spawned enemies are elite and cannot drop crates for 25 seconds."},
            new[]{"death","DEATH","XIII","IMMEDIATE","Reduce player health and vehicle durability to 1."},
            new[]{"chariot","THE CHARIOT","VII","20 SECOND CURSE","Enemies move faster and ranged enemies fire faster for 20 seconds."},
            new[]{"emperor","THE EMPEROR","IV","BOSS ENCOUNTER","Summon a boss ahead of its normal arrival."},
            new[]{"magician","THE MAGICIAN","I","CURSE / DURATION TBD","Greatly increase ranged enemy spawn rate and strength."},
            new[]{"world","THE WORLD","XXI","120 SECOND CURSE","Delay XP Fountain and crate spawns for 2 minutes."},
            new[]{"fool","THE FOOL","0","IMMEDIATE","Extend the mission by 5 minutes; enemy threat continues to increase."},
            new[]{"priestess","THE HIGH PRIESTESS","II","15 SECOND CURSE","Drones become invulnerable for 15 seconds."},
            new[]{"lovers","THE LOVERS","VI","60 SECOND CURSE","Enemies have double health for 60 seconds."},
            new[]{"justice","JUSTICE","XI","CURSE / DURATION TBD","Headshots only. Exact damage rules and duration undecided."}
        };
        var result=new TarotCardDefinition[drafts.Length];
        for(int i=0;i<drafts.Length;i++)
        {
            var d=drafts[i];string path=folder+"/Tarot_"+d[0]+".asset";var card=AssetDatabase.LoadAssetAtPath<TarotCardDefinition>(path);
            if(card==null){card=CreateInstance<TarotCardDefinition>();card.cardId=d[0];card.displayName=d[1];card.numeral=d[2];card.consequenceType=d[3];card.description=d[4];AssetDatabase.CreateAsset(card,path);}
            result[i]=card;
        }
        AssetDatabase.SaveAssets();return result;
    }
    private static RectTransform Node(string name,Transform parent)
    {var go=new GameObject(name,typeof(RectTransform));Undo.RegisterCreatedObjectUndo(go,"Create "+name);Undo.SetTransformParent(go.transform,parent,"Parent "+name);go.layer=parent.gameObject.layer;var r=(RectTransform)go.transform;r.localScale=Vector3.one;r.localRotation=Quaternion.identity;r.localPosition=Vector3.zero;return r;}
    private static void Place(RectTransform r,float w,float h,float x,float y){r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.sizeDelta=new Vector2(w,h);r.anchoredPosition=new Vector2(x,y);}
    private static void Stretch(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.pivot=new Vector2(.5f,.5f);r.offsetMin=r.offsetMax=Vector2.zero;}
    private static T Graphic<T>(RectTransform r) where T:UnityEngine.UI.Graphic
    {if(r.GetComponent<CanvasRenderer>()==null)Undo.AddComponent<CanvasRenderer>(r.gameObject);var g=Undo.AddComponent<T>(r.gameObject);g.color=Color.white;g.raycastTarget=false;return g;}
    private TextMeshProUGUI Label(RectTransform parent,string name,string text,float w,float h,float x,float y,float fs,Color color,bool bold)
    {var r=Node(name,parent);Place(r,w,h,x,y);var t=Graphic<TextMeshProUGUI>(r);t.font=font;t.fontSize=fs;t.color=color;t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;t.alignment=TextAlignmentOptions.Center;t.enableWordWrapping=true;t.text=text;return t;}
    private static void Ref(SerializedObject so,string field,UnityEngine.Object value){var p=so.FindProperty(field);if(p==null)throw new InvalidOperationException("Missing serialized field "+field);p.objectReferenceValue=value;}
    private static void SetFloat(SerializedObject so,string field,float value){var p=so.FindProperty(field);if(p!=null)p.floatValue=value;}
    private static void SetInt(SerializedObject so,string field,int value){var p=so.FindProperty(field);if(p!=null)p.intValue=value;}
    private static void SetColor(SerializedObject so,string field,Color value){var p=so.FindProperty(field);if(p!=null)p.colorValue=value;}
}
