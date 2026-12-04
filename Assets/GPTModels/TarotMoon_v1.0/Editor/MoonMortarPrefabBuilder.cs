#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Creates native, editable Unity prefabs and a configured Tarot effect. Never edits the scene or deck.</summary>
public static class MoonMortarPrefabBuilder
{
    private static string folder;
    private static Material hull, dark, trim, cold, flash, smoke, sparks, dirt, ring, marker;
    [MenuItem("Tools/Combat FX/Create Moon Mortar Kit")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Create the Moon kit outside Play Mode."); return; }
        var groundShader=Shader.Find("Custom/VehicularSlaughter/MoonMortarGround");
        var particleShader=Shader.Find("Custom/VehicularSlaughter/MoonMortarParticle");
        var standard=Shader.Find("Standard");
        if (groundShader==null || particleShader==null || standard==null)
        { Debug.LogError("Moon: import both included shaders and fix any compilation errors first."); return; }
        string chosen=EditorUtility.OpenFolderPanel("Choose an Assets folder for the Moon kit",Application.dataPath,"");
        if (string.IsNullOrEmpty(chosen)) return;
        chosen=Path.GetFullPath(chosen).Replace('\\','/'); string assets=Path.GetFullPath(Application.dataPath).Replace('\\','/');
        if (chosen!=assets && !chosen.StartsWith(assets+"/",System.StringComparison.OrdinalIgnoreCase)) { Debug.LogError("Choose a folder inside Assets."); return; }
        string parent="Assets"+chosen.Substring(assets.Length);
        string path=AssetDatabase.GenerateUniqueAssetPath(parent+"/MoonMortarGenerated");
        string guid=AssetDatabase.CreateFolder(parent,Path.GetFileName(path)); folder=AssetDatabase.GUIDToAssetPath(guid);
        if (string.IsNullOrEmpty(folder)) { Debug.LogError("Moon: could not create asset folder."); return; }
        try
        {
            hull=Opaque(standard,"Hull",new Color(.25f,.31f,.29f),.15f);
            dark=Opaque(standard,"DarkSteel",new Color(.085f,.115f,.12f),.15f);
            trim=Opaque(standard,"EdgeTrim",new Color(.48f,.54f,.50f),.2f);
            cold=Opaque(standard,"LunarCore",new Color(.30f,.59f,.78f),.25f);
            cold.EnableKeyword("_EMISSION");cold.SetColor("_EmissionColor",new Color(.28f,.72f,1.35f)); EditorUtility.SetDirty(cold);
            var soft=Texture("Soft",0); var cloud=Texture("Smoke",1); var chip=Texture("Debris",2); var circle=Texture("Ring",3);
            flash=ParticleMaterial(particleShader,"Flash",soft,true,new Color(2.5f,2.1f,1.65f,1f));
            smoke=ParticleMaterial(particleShader,"Smoke",cloud,false,Color.white);
            sparks=ParticleMaterial(particleShader,"Sparks",soft,true,new Color(2f,1.7f,1.3f,1f));
            dirt=ParticleMaterial(particleShader,"Dirt",chip,false,Color.white);
            ring=ParticleMaterial(particleShader,"Shockwave",circle,true,new Color(1.3f,1.05f,.75f,1f));
            marker=new Material(groundShader); AssetDatabase.CreateAsset(marker,folder+"/GroundMarker.mat");
            var shell=BuildShell(); var launch=BuildLaunch(); var impact=BuildImpact();
            var icon=FindIcon(); var mortar=BuildMortar(shell,launch,impact,icon);
            var effect=ScriptableObject.CreateInstance<TarotMoonEffect>();
            var es = new SerializedObject(effect);
            Ref(es, "placementPrefab", BuildPlacement(mortar));
            es.FindProperty("placementAnimationSeconds").floatValue = 1.34f;
            es.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(effect,folder+"/Effect_Moon.asset");
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();Selection.activeObject=effect;EditorGUIUtility.PingObject(effect);
            Debug.Log("Moon kit generated at "+folder+". Assign Effect_Moon to the existing Moon card, enable it for live draws. No scene or existing card assets changed.",effect);
        }
        catch(System.Exception ex) { Debug.LogException(ex); Debug.LogWarning("Moon generation failed; partially generated assets remain in "+folder); }
    }
    private static Material Opaque(Shader shader,string name,Color color,float smoothness)
    {
        var m=new Material(shader);m.color=color;m.SetFloat("_Glossiness",smoothness);m.SetFloat("_Metallic",.15f);
        AssetDatabase.CreateAsset(m,folder+"/"+name+".mat");return m;
    }
    private static Material ParticleMaterial(Shader shader,string name,Texture2D tex,bool additive,Color tint)
    {
        var m=new Material(shader);m.SetTexture("_MainTex",tex);m.SetColor("_Tint",tint);
        m.SetFloat("_DstBlend",(float)(additive?BlendMode.One:BlendMode.OneMinusSrcAlpha));m.SetFloat("_Additive",additive?1f:0f);
        AssetDatabase.CreateAsset(m,folder+"/FX_"+name+".mat");return m;
    }
    private static Texture2D Texture(string name,int type)
    {
        const int n=64; var tex=new Texture2D(n,n,TextureFormat.RGBA32,false);tex.name=name;tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Bilinear;
        var px=new Color32[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float u=(x+.5f)/n*2f-1f,v=(y+.5f)/n*2f-1f,r=Mathf.Sqrt(u*u+v*v),a;
            if(type==0) a=Mathf.Pow(Mathf.Max(0f,1f-r),1.7f);
            else if(type==1) a=Mathf.Pow(Mathf.Max(0f,1f-r),.9f)*Mathf.Lerp(.38f,1f,Mathf.PerlinNoise(u*3.1f+7f,v*3.1f+13f));
            else if(type==2) a=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.72f,.86f,Mathf.Max(Mathf.Abs(u+.22f*v),Mathf.Abs(v-.32f*u))));
            else a=Mathf.Exp(-Mathf.Pow((r-.78f)/.075f,2f))*Mathf.Clamp01((1f-r)*12f);
            px[y*n+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(Mathf.Clamp01(a)*255f));
        }
        tex.SetPixels32(px);tex.Apply();AssetDatabase.CreateAsset(tex,folder+"/Tex_"+name+".asset");return tex;
    }
    private static Transform Node(string name,Transform parent,Vector3 position)
    {var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=position;return go.transform;}
    private static GameObject Part(string name,Transform parent,PrimitiveType type,Vector3 pos,Vector3 size,Material mat,Vector3 rotation=default(Vector3),bool solid=false)
    {
        var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localScale=size;go.transform.localEulerAngles=rotation;
        if(!solid) Object.DestroyImmediate(go.GetComponent<Collider>());go.GetComponent<MeshRenderer>().sharedMaterial=mat;return go;
    }
    private static GameObject Save(GameObject root,string name)
    {try{return PrefabUtility.SaveAsPrefabAsset(root,folder+"/"+name+".prefab");}finally{Object.DestroyImmediate(root);}}
    private static ParticleSystem FX(Transform parent,string name,Material mat,int count,float lifeMin,float lifeMax,float speedMin,float speedMax,float sizeMin,float sizeMax,
        Color start,Color end,float angle,float radius,float gravity,bool loop=false,float rate=0f,bool stretch=false,float delay=0f)
    {
        var t=Node(name,parent,Vector3.zero);var ps=t.gameObject.AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;main.loop=loop;main.duration=loop?2f:Mathf.Max(.2f,delay+.15f);main.playOnAwake=false;
        main.startLifetime=new ParticleSystem.MinMaxCurve(lifeMin,lifeMax);main.startSpeed=new ParticleSystem.MinMaxCurve(speedMin,speedMax);main.startSize=new ParticleSystem.MinMaxCurve(sizeMin,sizeMax);
        main.startRotation=new ParticleSystem.MinMaxCurve(-Mathf.PI,Mathf.PI);main.startColor=start;main.gravityModifier=gravity;main.simulationSpace=ParticleSystemSimulationSpace.World;
        main.scalingMode=ParticleSystemScalingMode.Hierarchy;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;main.stopAction=ParticleSystemStopAction.None;main.maxParticles=loop?96:Mathf.Max(4,count+4);
        var em=ps.emission;em.enabled=true;em.rateOverTime=loop?rate:0f;em.rateOverDistance=0f;
        if(!loop)em.SetBursts(new[]{new ParticleSystem.Burst(delay,(short)count)});
        var sh=ps.shape;sh.enabled=true;sh.shapeType=ParticleSystemShapeType.Cone;sh.angle=angle;sh.radius=radius;sh.rotation=Vector3.zero;
        var col=ps.colorOverLifetime;col.enabled=true;var grad=new Gradient();
        grad.SetKeys(new[]{new GradientColorKey(Color.white,0f),new GradientColorKey(end,1f)},new[]{new GradientAlphaKey(0f,0f),new GradientAlphaKey(1f,.07f),new GradientAlphaKey(.85f,.3f),new GradientAlphaKey(0f,1f)});col.color=grad;
        var size=ps.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(new Keyframe(0f,.65f),new Keyframe(.25f,1f),new Keyframe(1f,mat==smoke?1.8f:.05f)));
        var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=mat;renderer.renderMode=stretch?ParticleSystemRenderMode.Stretch:ParticleSystemRenderMode.Billboard;
        if(stretch){renderer.lengthScale=2.1f;renderer.velocityScale=.045f;}
        renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
        renderer.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
        return ps;
    }
    private static GameObject BuildShell()
    {
        var root=new GameObject("MoonMortar_Shell");var t=root.transform;
        Part("Steel body",t,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.35f,.48f,.35f),trim,new Vector3(90,0,0));
        Part("Nose",t,PrimitiveType.Sphere,new Vector3(0,0,.49f),new Vector3(.35f,.35f,.4f),dark);
        Part("Luminous tail band",t,PrimitiveType.Cylinder,new Vector3(0,0,-.4f),new Vector3(.4f,.075f,.4f),cold,new Vector3(90,0,0));
        var trail=FX(t,"Cold smoke trail",smoke,0,.65f,1.4f,.2f,.7f,.45f,.85f,new Color(.65f,.83f,1f,.65f),new Color(.68f,.78f,.87f),18f,.08f,-.08f,true,44f);
        trail.transform.localPosition=new Vector3(0,0,-.52f);trail.transform.localEulerAngles=new Vector3(0,180,0);
        var trailEmission=trail.emission;trailEmission.rateOverDistance=1.5f;
        var trailMain=trail.main;trailMain.maxParticles=192;
        // Thin continuous cold streak remains readable at long range, even between smoke puffs.
        var streak=Node("Cold ballistic streak",t,new Vector3(0,0,-.5f)).gameObject.AddComponent<TrailRenderer>();
        streak.sharedMaterial=sparks;streak.time=.7f;streak.minVertexDistance=.3f;streak.widthMultiplier=.38f;
        streak.widthCurve=new AnimationCurve(new Keyframe(0f,1f),new Keyframe(1f,0f));
        var streakGradient=new Gradient();streakGradient.SetKeys(new[]{new GradientColorKey(new Color(.72f,.87f,1f),0f),new GradientColorKey(new Color(.32f,.53f,.78f),1f)},new[]{new GradientAlphaKey(.85f,0f),new GradientAlphaKey(0f,1f)});
        streak.colorGradient=streakGradient;streak.shadowCastingMode=ShadowCastingMode.Off;streak.receiveShadows=false;
        var glow=FX(t,"Pale exhaust glints",sparks,0,.18f,.34f,.3f,1.2f,.15f,.3f,new Color(.58f,.83f,1f,.75f),new Color(.3f,.6f,1f),15f,.04f,0f,true,24f,true);
        glow.transform.localPosition=trail.transform.localPosition;glow.transform.localRotation=trail.transform.localRotation;
        return Save(root,"MoonMortar_Shell");
    }
    private static GameObject BuildLaunch()
    {
        var root=new GameObject("MoonMortar_LaunchFX");var t=root.transform;
        FX(t,"Flash",flash,1,.12f,.16f,0f,0f,2.2f,2.6f,new Color(.79f,.91f,1f,1f),new Color(.4f,.65f,1f),0f,0f,0f);
        FX(t,"Launch sparks",sparks,18,.2f,.45f,8f,16f,.12f,.23f,new Color(.75f,.91f,1f,1f),new Color(.4f,.7f,1f),25f,.12f,.7f,false,0f,true);
        FX(t,"Cold discharge smoke",smoke,12,.65f,1.5f,2f,5f,.6f,1.3f,new Color(.62f,.72f,.77f,.65f),new Color(.7f,.78f,.82f),40f,.25f,-.08f);
        return Save(root,"MoonMortar_LaunchFX");
    }
    private static GameObject BuildImpact()
    {
        var root=new GameObject("MoonMortar_ImpactFX");var t=root.transform;
        FX(t,"Contact flash",flash,1,.18f,.24f,0f,0f,7f,8f,new Color(1f,.83f,.55f,1f),new Color(1f,.35f,.08f),0f,0f,0f);
        var shock=FX(t,"Compression ring",ring,1,.32f,.42f,0f,0f,8f,9f,new Color(1f,.78f,.42f,.9f),new Color(1f,.4f,.1f),0f,0f,0f);
        shock.transform.localPosition=Vector3.up*.25f;
        var sr=shock.GetComponent<ParticleSystemRenderer>();sr.alignment=ParticleSystemRenderSpace.World;
        var sm=shock.main;sm.startRotation3D=true;sm.startRotationX=Mathf.PI*.5f;sm.startRotationY=0f;sm.startRotationZ=0f;
        var sz=shock.sizeOverLifetime;sz.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(new Keyframe(0f,.08f),new Keyframe(.35f,.75f),new Keyframe(1f,1.4f)));
        var p=FX(t,"Metallic hot sparks",sparks,44,.3f,.85f,9f,22f,.13f,.29f,new Color(1f,.8f,.42f,1f),new Color(1f,.26f,.06f),70f,.3f,1.2f,false,0f,true);p.transform.localEulerAngles=new Vector3(-90,0,0);
        p=FX(t,"Ground debris",dirt,30,.6f,1.3f,5f,12f,.22f,.52f,new Color(.38f,.34f,.28f,1f),new Color(.65f,.59f,.5f),62f,.55f,1.35f);p.transform.localEulerAngles=new Vector3(-90,0,0);
        p=FX(t,"Dust eruption",smoke,18,1.05f,2.1f,2f,5f,1.2f,2.4f,new Color(.48f,.43f,.36f,.72f),new Color(.78f,.71f,.6f),70f,.9f,.08f,false,0f,false,.03f);p.transform.localEulerAngles=new Vector3(-90,0,0);
        p=FX(t,"Lingering smoke",smoke,12,2f,3.8f,.7f,2f,1.1f,2.2f,new Color(.23f,.25f,.25f,.58f),new Color(.65f,.65f,.62f),28f,.45f,-.07f,false,0f,false,.1f);p.transform.localEulerAngles=new Vector3(-90,0,0);
        // Shared ExplosionUtility instantiates destruction VFX without explicitly playing them.
        foreach(var ps in root.GetComponentsInChildren<ParticleSystem>(true)){var main=ps.main;main.playOnAwake=true;}
        return Save(root,"MoonMortar_ImpactFX");
    }
    private static AudioClip Audio(string name)
    {
        foreach(string guid in AssetDatabase.FindAssets(name+" t:AudioClip"))
        {var a=AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));if(a!=null && a.name==name)return a;}return null;
    }
    private static Sprite FindIcon()
    {
        foreach(string guid in AssetDatabase.FindAssets("MoonMortar_Compass t:Texture2D"))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);if(Path.GetFileNameWithoutExtension(path)!="MoonMortar_Compass")continue;
            var imp=AssetImporter.GetAtPath(path) as TextureImporter;
            if(imp!=null){imp.textureType=TextureImporterType.Sprite;imp.spriteImportMode=SpriteImportMode.Single;imp.alphaIsTransparency=true;imp.mipmapEnabled=false;imp.SaveAndReimport();}
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        return null;
    }
    private static void Ref(SerializedObject so,string field,Object value){so.FindProperty(field).objectReferenceValue=value;}
    private static T Asset<T>(string guid) where T : Object
    {
        return AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
    }

    private static void FitHardware(Transform chassis, Transform yoke, Transform tube, Transform core)
    {
        var model = Asset<GameObject>("9a18f23a136b4b1f940ce81e92ed9c75");
        var paint = Asset<Material>("e83eef25715eed64c8b7c850efa5361d");
        var steel = Asset<Material>("d5f5252d502ad1d44922292ab2526e09");
        var edging = Asset<Material>("5279ccfe89617194e9a5b40e68409151");
        foreach (var source in model.GetComponentsInChildren<MeshFilter>(true))
        {
            // OBJ groups are authored in their assembly's pivot space.
            string[] group = source.sharedMesh.name.Split('_');
            Transform parent = group[0] == "Chassis" ? chassis : group[0] == "Yoke" ? yoke : tube;
            var part = Node(source.sharedMesh.name, parent, Vector3.zero).gameObject;
            part.layer = chassis.gameObject.layer;
            part.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = group[1] == "Hull" ? paint : group[1] == "Steel" ? steel : edging;
        }
        core.localPosition = new Vector3(1.11f, 1.65f, -.99f);
        core.localScale = new Vector3(.49f, .58f, .49f);
        var baseBox = chassis.GetComponent<BoxCollider>();
        baseBox.center = new Vector3(0, .54f, 0);
        baseBox.size = new Vector3(3.82f, 1.08f, 3.42f);
        var bore = tube.gameObject.AddComponent<CapsuleCollider>();
        bore.direction = 2;
        bore.center = Vector3.forward * .9f;
        bore.radius = .49f;
        bore.height = 3.77f;
    }

    // The existing placement clips animate a hand and a payload with these binding paths.
    // Scale their choreography together, then restore the mortar's world scale inside the payload.
    private static GameObject BuildPlacement(GameObject mortar)
    {
        var source = Asset<GameObject>("5a042c2fe4dc08c4899d04d266838e40");
        var root = new GameObject("MoonMortar_Placement");
        root.transform.localScale = Vector3.one * .42f;
        var animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController = source.GetComponent<Animator>().runtimeAnimatorController;
        var hand = source.transform.Find("GodHando (1)");
        Object.Instantiate(hand.gameObject, root.transform, false).name = hand.name;
        var mount = Node("SolarTower_Test", root.transform, Vector3.zero);
        var placed = (GameObject)PrefabUtility.InstantiatePrefab(mortar, mount);
        placed.transform.localPosition = Vector3.zero;
        placed.transform.localRotation = Quaternion.identity;
        placed.transform.localScale = Vector3.one / .42f;
        return Save(root, "MoonMortar_Placement");
    }
    private static void ConfigurePresentation(SerializedObject attack, Renderer core, GameObject impact)
    {
        Ref(attack, "emissiveCore", core);
        Ref(attack, "placementSound", Asset<AudioClip>("19a610c6cf8cacc4b9815f4be4f858a6"));
        var source = impact.transform.Find("Dust eruption").GetComponent<ParticleSystem>();
        var dust = Object.Instantiate(source, ((MortarEmplacementAttack)attack.targetObject).transform, false);
        dust.name = "Landing dust";
        dust.transform.localScale = Vector3.one * .72f;
        var main = dust.main;
        main.playOnAwake = false;
        var particles = attack.FindProperty("placementParticles");
        particles.arraySize = 1;
        particles.GetArrayElementAtIndex(0).objectReferenceValue = dust;
    }

    private static GameObject BuildMortar(GameObject shell,GameObject launch,GameObject impact,Sprite icon)
    {
        var root=new GameObject("MoonMortar_Emplacement");var t=root.transform;
        root.AddComponent<BoxCollider>();
        var yaw = Node("YawPivot", t, new Vector3(0, 1.1f, 0));
        var receiver = Node("Receiver", yaw, new Vector3(0, .6f, 0)).gameObject.AddComponent<BoxCollider>();
        receiver.size = new Vector3(1.55f, .96f, 1.65f);
        var pitch = Node("PitchPivot", yaw, new Vector3(0, .78f, 0));
        var recoil = Node("RecoilPivot", pitch, Vector3.zero);
        var muzzle = Node("ShellOrigin", recoil, new Vector3(0, 0, 2.82f));
        var core = Part("Exposed lunar ammunition core", t, PrimitiveType.Cube, Vector3.zero, Vector3.one, cold, Vector3.zero, true);
        FitHardware(t, yaw, recoil, core.transform);
        var aim=Node("AimPoint",t,new Vector3(0,.9f,0));var mark=Node("MarkPoint",t,new Vector3(0,4.7f,0));
        foreach(var tr in root.GetComponentsInChildren<Transform>(true))tr.gameObject.layer=7;
        var structure=root.AddComponent<DestructibleEnemyStructure>();var so=new SerializedObject(structure);
        so.FindProperty("maxHealth").floatValue=400f;so.FindProperty("xpReward").floatValue=150f;Ref(so,"aimPoint",aim);Ref(so,"markPoint",mark);
        Ref(so,"compassIcon",icon);so.FindProperty("compassColor").colorValue=new Color(.65f,.83f,1f);Ref(so,"destructionEffect",impact);
        so.FindProperty("destructionEffectScale").floatValue=1.25f;Ref(so,"destructionSound",Audio("MoonMortar_Impact"));so.ApplyModifiedPropertiesWithoutUndo();
        var weak=root.AddComponent<WeakpointZones>();var ws=new SerializedObject(weak);var zones=ws.FindProperty("zones");zones.arraySize=1;var zone=zones.GetArrayElementAtIndex(0);
        zone.FindPropertyRelative("label").stringValue="Lunar ammunition core";zone.FindPropertyRelative("enabled").boolValue=true;zone.FindPropertyRelative("anchor").objectReferenceValue=core.transform;
        zone.FindPropertyRelative("localCenter").vector3Value=Vector3.zero;zone.FindPropertyRelative("localSize").vector3Value=Vector3.one*1.04f;zone.FindPropertyRelative("damageMultiplier").floatValue=2f;
        zone.FindPropertyRelative("detectionMode").enumValueIndex=1;ws.ApplyModifiedPropertiesWithoutUndo();
        var attack=root.AddComponent<MortarEmplacementAttack>();var a=new SerializedObject(attack);
        Ref(a,"yawPivot",yaw);Ref(a,"pitchPivot",pitch);Ref(a,"recoilPivot",recoil);Ref(a,"shellOrigin",muzzle);Ref(a,"shellPrefab",shell);Ref(a,"launchPrefab",launch);Ref(a,"impactPrefab",impact);Ref(a,"groundMarkerMaterial",marker);
        ConfigurePresentation(a, core.GetComponent<Renderer>(), impact);
        Ref(a,"launchSound",Audio("MoonMortar_Launch"));Ref(a,"incomingSound",Audio("MoonMortar_Incoming"));Ref(a,"impactSound",Audio("MoonMortar_Impact"));a.ApplyModifiedPropertiesWithoutUndo();
        return Save(root,"MoonMortar_Emplacement");
    }
}
#endif
