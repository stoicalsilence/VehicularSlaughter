#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Creates native editable prefabs and meshes. Does not alter project layers, scenes or existing Moon assets.</summary>
public static class HeloPrefabBuilder
{
    private static string folder;
    private static Material hull, armor, dark, edge, sensor, core, amber, rotor, smoke, hot, sparks, trail;
    [MenuItem("Tools/Combat FX/Create HELO Boss Kit")]
    public static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogWarning("Create the HELO kit outside Play Mode.");return;}
        Shader standard=Shader.Find("Standard"), markerShader=Shader.Find("Custom/VehicularSlaughter/MoonMortarGround"), particleShader=Shader.Find("Custom/VehicularSlaughter/MoonMortarParticle");
        if(standard==null || markerShader==null || particleShader==null){Debug.LogError("HELO requires the existing Moon Mortar Ground and Particle shaders (Built-in RP). Import the Moon shaders first.");return;}
        string chosen=EditorUtility.OpenFolderPanel("Choose an Assets folder for HELO",Application.dataPath,"");if(string.IsNullOrEmpty(chosen))return;
        string basePath=Path.GetFullPath(Application.dataPath).Replace('\\','/');chosen=Path.GetFullPath(chosen).Replace('\\','/');
        if(chosen!=basePath && !chosen.StartsWith(basePath+"/",StringComparison.OrdinalIgnoreCase)){Debug.LogError("Choose a folder inside Assets.");return;}
        string parent="Assets"+chosen.Substring(basePath.Length), path=AssetDatabase.GenerateUniqueAssetPath(parent+"/HELO_Generated");
        folder=AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent,Path.GetFileName(path)));
        if(string.IsNullOrEmpty(folder)){Debug.LogError("Could not create HELO asset folder.");return;}
        try
        {
            hull=Opaque(standard,"Hull",new Color(.31f,.37f,.35f),.18f);
            armor=Opaque(standard,"Armor",new Color(.43f,.48f,.44f),.17f);
            dark=Opaque(standard,"DarkSteel",new Color(.095f,.125f,.13f),.22f);
            edge=Opaque(standard,"EdgeTrim",new Color(.58f,.61f,.55f),.24f);
            rotor=Opaque(standard,"Rotor",new Color(.145f,.18f,.18f),.18f);
            sensor=Opaque(standard,"Sensor",new Color(.18f,.43f,.52f),.3f,new Color(.18f,1.0f,1.55f));
            core=Opaque(standard,"CoolingCore",new Color(.25f,.54f,.60f),.3f,new Color(.18f,.95f,1.5f));
            amber=Opaque(standard,"HazardAmber",new Color(.85f,.49f,.13f),.18f,new Color(1.4f,.55f,.08f));
            Texture2D soft=MakeTexture("Soft",false), cloud=MakeTexture("Cloud",true);
            smoke=ParticleMaterial(particleShader,"Smoke",cloud,false,Color.white);
            hot=ParticleMaterial(particleShader,"Hot",soft,true,new Color(2.4f,1.7f,.95f,1f));
            sparks=ParticleMaterial(particleShader,"Sparks",soft,true,new Color(2.0f,1.35f,.7f,1f));
            Shader lineShader=Shader.Find("Sprites/Default");
            if(lineShader!=null){trail=new Material(lineShader);AssetDatabase.CreateAsset(trail,folder+"/GunTracer.mat");}
            Material marker=new Material(markerShader);AssetDatabase.CreateAsset(marker,folder+"/GroundMarker.mat");
            GameObject rocket=BuildRocket(), intercept=BuildBurst("HELO_InterceptFX",false), muzzle=BuildMuzzle(),
                launch=muzzle,
                impact=FindExact<GameObject>("MoonMortar_ImpactFX")??BuildBurst("HELO_ImpactFX",true);
            var prefab=BuildBoss(rocket,launch,impact,intercept,muzzle,marker,FindIcon());
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();Selection.activeObject=prefab;EditorGUIUtility.PingObject(prefab);
            Debug.Log("HELO kit created at "+folder+". Assign HELO.prefab to HordeManager > Final Boss Encounter > Boss Pool. No scene objects were modified.",prefab);
        }
        catch(Exception ex){Debug.LogException(ex);Debug.LogWarning("HELO kit generation did not finish. Partial assets are in "+folder);}
    }
    private static Material Opaque(Shader shader,string name,Color color,float smoothness,Color emission=default(Color))
    {
        var m=new Material(shader);m.color=color;m.SetFloat("_Glossiness",smoothness);m.SetFloat("_Metallic",.15f);
        if(emission.maxColorComponent>0f){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emission);}
        AssetDatabase.CreateAsset(m,folder+"/"+name+".mat");return m;
    }
    private static Material ParticleMaterial(Shader shader,string name,Texture2D texture,bool additive,Color tint)
    {
        var m=new Material(shader);m.SetTexture("_MainTex",texture);m.SetColor("_Tint",tint);m.SetFloat("_DstBlend",(float)(additive?BlendMode.One:BlendMode.OneMinusSrcAlpha));m.SetFloat("_Additive",additive?1f:0f);
        AssetDatabase.CreateAsset(m,folder+"/FX_"+name+".mat");return m;
    }
    private static Texture2D MakeTexture(string name,bool noise)
    {
        const int n=64;var tex=new Texture2D(n,n,TextureFormat.RGBA32,false);tex.name=name;tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Bilinear;
        var px=new Color32[n*n];for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float u=(x+.5f)*2f/n-1f,v=(y+.5f)*2f/n-1f,r=Mathf.Sqrt(u*u+v*v);
            float a=Mathf.Pow(Mathf.Max(0f,1f-r),noise?1.15f:1.75f);
            if(noise)a*=Mathf.Lerp(.4f,1f,Mathf.PerlinNoise(u*4f+8,v*4f+13));
            px[y*n+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(Mathf.Clamp01(a)*255));
        }
        tex.SetPixels32(px);tex.Apply();AssetDatabase.CreateAsset(tex,folder+"/Tex_"+name+".asset");return tex;
    }
    private static T FindExact<T>(string name) where T:Object
    {
        string filter=typeof(T)==typeof(GameObject)?"Prefab":typeof(T)==typeof(AudioClip)?"AudioClip":"Texture2D";
        foreach(string guid in AssetDatabase.FindAssets(name+" t:"+filter))
        {
            string p=AssetDatabase.GUIDToAssetPath(guid);if(Path.GetFileNameWithoutExtension(p)==name){var obj=AssetDatabase.LoadAssetAtPath<T>(p);if(obj!=null)return obj;}
        }
        return null;
    }
    private static AudioClip Audio(string primary,string fallback=null){return FindExact<AudioClip>(primary)??(fallback!=null?FindExact<AudioClip>(fallback):null);}
    private static Sprite FindIcon()
    {
        foreach(string guid in AssetDatabase.FindAssets("HELO_Compass t:Texture2D"))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);if(Path.GetFileNameWithoutExtension(path)!="HELO_Compass")continue;
            var imp=AssetImporter.GetAtPath(path) as TextureImporter;
            if(imp!=null && imp.textureType!=TextureImporterType.Sprite){imp.textureType=TextureImporterType.Sprite;imp.spriteImportMode=SpriteImportMode.Single;imp.alphaIsTransparency=true;imp.mipmapEnabled=false;imp.SaveAndReimport();}
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        return null;
    }
    private static Transform Node(string name,Transform parent,Vector3 pos)
    {var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=pos;return go.transform;}
    private static GameObject Part(string name,Transform parent,PrimitiveType type,Vector3 pos,Vector3 size,Material mat,Vector3 euler=default(Vector3))
    {
        var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localRotation=Quaternion.Euler(euler);go.transform.localScale=size;
        var collider=go.GetComponent<Collider>();if(collider!=null)Object.DestroyImmediate(collider);go.GetComponent<MeshRenderer>().sharedMaterial=mat;return go;
    }
    private static GameObject Box(string name,Transform p,Vector3 pos,Vector3 size,Material mat,Vector3 rot=default(Vector3))=>Part(name,p,PrimitiveType.Cube,pos,size,mat,rot);
    private static GameObject Tube(string name,Transform p,Vector3 pos,float diameter,float length,Material mat)=>Part(name,p,PrimitiveType.Cylinder,pos,new Vector3(diameter,length*.5f,diameter),mat,new Vector3(90,0,0));
    // Native, flat-shaded octagonal hull. Sections are (z, half-width, half-height, centre-y).
    private static void FacetedHull(string name,Transform parent,Vector4[] sections,Material mat)
    {
        Vector3[,] ring=new Vector3[sections.Length,8];
        Vector2[] cross={new Vector2(-.65f,1),new Vector2(.65f,1),new Vector2(1,.48f),new Vector2(1,-.48f),new Vector2(.65f,-1),new Vector2(-.65f,-1),new Vector2(-1,-.48f),new Vector2(-1,.48f)};
        for(int k=0;k<sections.Length;k++)for(int j=0;j<8;j++){Vector4 s=sections[k];ring[k,j]=new Vector3(cross[j].x*s.y,s.w+cross[j].y*s.z,s.x);}
        var vertices=new List<Vector3>();var indices=new List<int>();
        for(int k=0;k<sections.Length-1;k++)for(int j=0;j<8;j++)
        {int next=(j+1)%8;Quad(vertices,indices,ring[k,j],ring[k+1,j],ring[k+1,next],ring[k,next]);}
        for(int j=0;j<8;j++)
        {
            int next=(j+1)%8,k=sections.Length-1;Tri(vertices,indices,new Vector3(0,sections[0].w,sections[0].x),ring[0,j],ring[0,next]);
            Tri(vertices,indices,new Vector3(0,sections[k].w,sections[k].x),ring[k,next],ring[k,j]);
        }
        var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,folder+"/"+name+".asset");
        Transform node=Node(name,parent,Vector3.zero);node.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;node.gameObject.AddComponent<MeshRenderer>().sharedMaterial=mat;
    }
    private static void Quad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d){int i=v.Count;v.Add(a);v.Add(b);v.Add(c);v.Add(d);t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3);}
    private static void Tri(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c){int i=v.Count;v.Add(a);v.Add(b);v.Add(c);t.Add(i);t.Add(i+1);t.Add(i+2);}
    private static ParticleSystem FX(Transform parent,string name,Material mat,Vector3 pos,Vector3 rotation,bool loop,float rate,int count,Vector2 life,Vector2 speed,Vector2 size,Color color,float angle,float radius,float gravity,bool stretch=false)
    {
        var t=Node(name,parent,pos);t.localRotation=Quaternion.Euler(rotation);var ps=t.gameObject.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;main.loop=loop;main.playOnAwake=false;main.duration=loop?2f:.25f;main.startLifetime=new ParticleSystem.MinMaxCurve(life.x,life.y);main.startSpeed=new ParticleSystem.MinMaxCurve(speed.x,speed.y);main.startSize=new ParticleSystem.MinMaxCurve(size.x,size.y);main.startColor=color;main.startRotation=new ParticleSystem.MinMaxCurve(-Mathf.PI,Mathf.PI);main.gravityModifier=gravity;main.simulationSpace=ParticleSystemSimulationSpace.World;main.scalingMode=ParticleSystemScalingMode.Hierarchy;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;main.maxParticles=loop?128:Mathf.Max(8,count+4);
        var em=ps.emission;em.enabled=true;em.rateOverTime=loop?rate:0f;em.rateOverDistance=0f;if(!loop)em.SetBursts(new[]{new ParticleSystem.Burst(0f,(short)count)});
        var shape=ps.shape;shape.enabled=true;shape.shapeType=angle>=179?ParticleSystemShapeType.Sphere:ParticleSystemShapeType.Cone;shape.radius=radius;shape.angle=Mathf.Min(angle,89f);
        var grad=new Gradient();grad.SetKeys(new[]{new GradientColorKey(Color.white,0f),new GradientColorKey(mat==smoke?new Color(.7f,.72f,.73f):new Color(1f,.47f,.12f),1f)},new[]{new GradientAlphaKey(.7f,0f),new GradientAlphaKey(1f,.09f),new GradientAlphaKey(.65f,.4f),new GradientAlphaKey(0f,1f)});
        var col=ps.colorOverLifetime;col.enabled=true;col.color=grad;
        var sz=ps.sizeOverLifetime;sz.enabled=true;sz.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(new Keyframe(0,.65f),new Keyframe(.25f,1f),new Keyframe(1,mat==smoke?1.9f:.08f)));
        var ren=ps.GetComponent<ParticleSystemRenderer>();ren.sharedMaterial=mat;ren.renderMode=stretch?ParticleSystemRenderMode.Stretch:ParticleSystemRenderMode.Billboard;if(stretch){ren.lengthScale=2.1f;ren.velocityScale=.05f;}
        ren.shadowCastingMode=ShadowCastingMode.Off;ren.receiveShadows=false;ren.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});return ps;
    }
    private static GameObject Save(GameObject root,string name)
    {try{return PrefabUtility.SaveAsPrefabAsset(root,folder+"/"+name+".prefab");}finally{Object.DestroyImmediate(root);}}
    private static GameObject BuildRocket()
    {
        var go=new GameObject("HELO_Rocket");Transform t=go.transform;
        Tube("Rocket body",t,Vector3.zero,.27f,.87f,edge);Tube("Nose band",t,new Vector3(0,0,.31f),.285f,.15f,dark);
        Part("Rounded nose",t,PrimitiveType.Sphere,new Vector3(0,0,.43f),new Vector3(.27f,.27f,.4f),dark);
        Tube("Exhaust nozzle",t,new Vector3(0,0,-.46f),.31f,.12f,dark);Tube("Propulsion core",t,new Vector3(0,0,-.53f),.22f,.055f,amber);
        for(int i=0;i<4;i++){var fin=Node("Fin pivot",t,new Vector3(0,0,-.34f));fin.localEulerAngles=new Vector3(0,0,i*90f);Box("Tail fin",fin,new Vector3(.19f,0,0),new Vector3(.18f,.035f,.25f),armor);}
        FX(t,"Exhaust glow",hot,new Vector3(0,0,-.55f),new Vector3(0,180,0),true,75,0,new Vector2(.12f,.25f),new Vector2(1.8f,3.8f),new Vector2(.22f,.38f),new Color(1,.8f,.42f,.95f),9,.045f,0,true);
        FX(t,"Rocket smoke",smoke,new Vector3(0,0,-.58f),new Vector3(0,180,0),true,42,0,new Vector2(.65f,1.25f),new Vector2(.45f,.85f),new Vector2(.38f,.62f),new Color(.72f,.76f,.76f,.7f),15,.06f,-.08f);
        return Save(go,"HELO_Rocket");
    }
    private static GameObject BuildMuzzle(string name="HELO_GunMuzzleFX")
    {
        var go=new GameObject(name);FX(go.transform,"Flash",hot,Vector3.zero,Vector3.zero,false,0,4,new Vector2(.04f,.10f),new Vector2(.2f,1f),new Vector2(.25f,.5f),new Color(1f,.82f,.35f,1),25,.05f,0);
        FX(go.transform,"Sparks",sparks,Vector3.zero,Vector3.zero,false,0,5,new Vector2(.08f,.18f),new Vector2(5f,11f),new Vector2(.07f,.13f),new Color(1f,.7f,.25f,1),15,.02f,0,true);return Save(go,name);
    }
    private static GameObject BuildBurst(string name,bool large)
    {
        var go=new GameObject(name);Transform t=go.transform;float scale=large?1.6f:1f;
        FX(t,"Flash",hot,Vector3.zero,Vector3.zero,false,0,5,new Vector2(.13f,.24f),new Vector2(.1f,1f),new Vector2(.9f,1.9f)*scale,new Color(1,.8f,.4f,1),180,.16f,0);
        FX(t,"Fire fragments",sparks,Vector3.zero,Vector3.zero,false,0,24,new Vector2(.2f,.6f),new Vector2(5f,13f)*scale,new Vector2(.12f,.23f),new Color(1,.65f,.25f,1),180,.1f,.3f,true);
        FX(t,"Smoke",smoke,Vector3.zero,Vector3.zero,false,0,16,new Vector2(.8f,1.6f),new Vector2(1f,2.7f),new Vector2(.6f,1.2f)*scale,new Color(.25f,.26f,.26f,.75f),180,.15f,-.15f);
        return Save(go,name);
    }
    private static void FitFairings(Transform model, Material canopy)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Helo_boss/Art/HELOFairings.obj");
        var finishes = new Dictionary<string, Material>
        {
            { "Paint", AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ambientcg/MetalPlates/GreenMetalPlates.mat") },
            { "Steel", AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ambientcg/metalblack/metalblack.mat") },
            { "Trim", AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ambientcg/metalwhite/metalwhitedarker.mat") },
            { "Glass", canopy }
        };
        foreach (var group in source.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh mesh = group.sharedMesh;
            Transform panel = Node("Airframe " + mesh.name, model, Vector3.zero);
            panel.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            panel.gameObject.AddComponent<MeshRenderer>().sharedMaterial = finishes[mesh.name];
        }
        foreach (Transform part in model)
        {
            if (part.name != "Angled sensor glass") continue;
            float side = Mathf.Sign(part.localPosition.x);
            part.localPosition = new Vector3(side * .38f, .22f, 2.53f);
            part.localScale = new Vector3(.57f, .17f, .12f);
            part.localRotation = Quaternion.Euler(12f, side * 12f, 0f);
        }
    }
    private static void FitFlightHardware(Transform model, HeloBoss helo)
    {
        var painted = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ambientcg/MetalPlates/GreenMetalPlates.mat");
        var steel = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ambientcg/metalblack/metalblack.mat");
        var trim = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ambientcg/metalwhite/metalwhitedarker.mat");
        var fittings = new SerializedObject(helo);
        for (int side = -1; side <= 1; side += 2)
        {
            var hinge = Node(side < 0 ? "Port cooling shutter" : "Starboard cooling shutter", model, new Vector3(side * .75f,-.89f,.17f));
            Box("Vented belly shutter",hinge,new Vector3(-side*.34f,0,0),new Vector3(.65f,.09f,1.22f),painted);
            for (int slot = -1; slot <= 1; slot++)
                Box("Cooling louvre",hinge,new Vector3(-side*.34f,-.063f,slot*.32f),new Vector3(.49f,.07f,.13f),trim,new Vector3(-14f,0,0));
            Tube("Shutter bearing",hinge,Vector3.zero,.18f,1.38f,steel);
            Ref(fittings,side < 0 ? "ventLeft" : "ventRight",hinge);

            var cheek = Node("Pod mounting bracket",model,new Vector3(side*1.67f,.06f,.10f));
            Box("Pod saddle",cheek,new Vector3(0,.09f,0),new Vector3(.73f,.16f,1.05f),painted,new Vector3(0,0,-side*9f));
            Box("Pylon brace",cheek,new Vector3(-side*.12f,.18f,-.08f),new Vector3(.60f,.13f,.26f),trim,new Vector3(0,0,-side*29f));
            Tube("Exhaust lip",model,new Vector3(side*1.08f,.77f,-1.80f),.73f,.12f,trim);
            Tube("Recessed exhaust",model,new Vector3(side*1.08f,.77f,-1.875f),.55f,.045f,steel);
            Box("Launch lamp surround",model,new Vector3(side*1.98f,.15f,.84f),new Vector3(.42f,.10f,.48f),steel);
            var lamp = Box("Pod ready lamp",model,new Vector3(side*1.98f,.21f,.84f),new Vector3(.29f,.07f,.34f),amber);
            Ref(fittings,side < 0 ? "portReadyLamp" : "starboardReadyLamp",lamp);
            var exhaust = FX(model,"Pod backblast",smoke,new Vector3(side*1.98f,-.34f,-.67f),new Vector3(0,180,0),
                false,0,9,new Vector2(.18f,.54f),new Vector2(3.2f,6f),new Vector2(.29f,.49f),
                new Color(.8f,.78f,.69f,.70f),22,.23f,0f);
            Ref(fittings,side < 0 ? "portBackblast" : "starboardBackblast",exhaust);
            Box("Tail recognition band",model,new Vector3(side*.31f,.42f,-4.40f),new Vector3(.055f,.30f,.19f),edge,new Vector3(0,0,-side*12f));
        }
        // A fork under the nose leaves the gun free to traverse between its bearings.
        Transform gun = model.Find("Gun pivot +Z");
        foreach (Transform part in model)
            if (part.name == "Rocket tip") part.GetComponent<Renderer>().sharedMaterial = trim;
        for (int side = -1; side <= 1; side += 2)
        {
            Box("Chin cradle arm",model,new Vector3(side*.38f,-.62f,1.83f),new Vector3(.15f,.46f,.49f),painted,new Vector3(-19,0,0));
            Part("Trunnion cap",gun,PrimitiveType.Cylinder,new Vector3(side*.34f,0,.12f),new Vector3(.33f,.07f,.33f),trim,new Vector3(0,0,90));
            Tube("Barrel jacket",gun,new Vector3(side*.135f,0,.62f),.19f,.32f,steel);
            Tube("Muzzle bore",gun,new Vector3(side*.135f,0,1.10f),.095f,.04f,steel);
        }
        Tube("Rangefinder bezel",model,new Vector3(0,-.15f,2.66f),.40f,.21f,trim);
        Tube("Rangefinder well",model,new Vector3(0,-.15f,2.78f),.32f,.06f,steel);
        Tube("Rangefinder lens",model,new Vector3(0,-.15f,2.815f),.19f,.02f,sensor);
        Transform radiator = model.Find("Exposed recovery core");
        radiator.localScale = Vector3.one;
        // The shutters expose hot tubes between two dark end tanks.
        for (int i = -2; i <= 2; i++)
            Tube("Hot coolant pipe",radiator,new Vector3(i*.22f,-.04f,0),.14f,.98f,amber);
        for (int side = -1; side <= 1; side += 2)
            Box("Manifold",radiator,new Vector3(0,-.02f,side*.48f),new Vector3(1.22f,.19f,.14f),steel);
        Box("Pipe retaining strap",radiator,new Vector3(0,-.105f,0),new Vector3(1.18f,.05f,.09f),trim);
        var dust = FX(model,"Rotor wash",smoke,Vector3.zero,Vector3.zero,true,0,0,new Vector2(.48f,.9f),Vector2.zero,
            new Vector2(.5f,1.15f),new Color(.57f,.50f,.37f,.32f),25,.08f,0);
        var strikes = FX(model,"Cannon ground strikes",smoke,Vector3.zero,Vector3.zero,true,0,0,new Vector2(.18f,.42f),Vector2.zero,
            new Vector2(.15f,.35f),new Color(.76f,.65f,.47f,.75f),20,.1f,.45f);
        var vapor = FX(model,"Coolant purge",smoke,new Vector3(0,-.96f,.17f),new Vector3(78f,0,0),false,0,13,
            new Vector2(.3f,.62f),new Vector2(1f,2.4f),new Vector2(.28f,.47f),new Color(.65f,.85f,.88f,.58f),50,.37f,0);
        Ref(fittings,"rotorDust",dust); Ref(fittings,"groundStrikes",strikes); Ref(fittings,"coolingVapor",vapor);
        fittings.ApplyModifiedPropertiesWithoutUndo();
    }
    private static void Solid(GameObject go,Vector3 center,Vector3 size){var c=go.AddComponent<BoxCollider>();c.center=center;c.size=size;}
    private static SerializedProperty Property(SerializedObject so,string field){var p=so.FindProperty(field);if(p==null)throw new InvalidOperationException("HELO installer: missing field "+field+" on "+so.targetObject.GetType().Name+".");return p;}
    private static void Ref(SerializedObject so,string field,Object value){Property(so,field).objectReferenceValue=value;}
    private static void Float(SerializedObject so,string field,float value){Property(so,field).floatValue=value;}
    private static void Bool(SerializedObject so,string field,bool value){Property(so,field).boolValue=value;}
    private static void Zone(SerializedProperty zones,int index,string label,Transform anchor,Vector3 size,float multiplier)
    {
        var z=zones.GetArrayElementAtIndex(index);z.FindPropertyRelative("label").stringValue=label;z.FindPropertyRelative("enabled").boolValue=true;z.FindPropertyRelative("anchor").objectReferenceValue=anchor;
        z.FindPropertyRelative("localCenter").vector3Value=Vector3.zero;z.FindPropertyRelative("localSize").vector3Value=size;z.FindPropertyRelative("damageMultiplier").floatValue=multiplier;z.FindPropertyRelative("detectionMode").enumValueIndex=0;
    }
    private static GameObject BuildBoss(GameObject rocket,GameObject launch,GameObject impact,GameObject intercept,GameObject muzzle,Material marker,Sprite icon)
    {
        var root=new GameObject("HELO");try
        {
            var helo=root.AddComponent<HeloBoss>();Transform rig=Node("Flight rig",root.transform,Vector3.zero), model=Node("Model",rig,Vector3.zero);
            FacetedHull("Fuselage",model,new[]{new Vector4(-2.2f,.55f,.49f,.12f),new Vector4(-1.5f,1.15f,.78f,.04f),new Vector4(-.5f,1.42f,.88f,.02f),new Vector4(1.35f,1.34f,.78f,0),new Vector4(2.1f,1.02f,.62f,-.06f),new Vector4(2.65f,.62f,.34f,-.17f)},hull);
            FacetedHull("Cockpit armor",model,new[]{new Vector4(.85f,.87f,.30f,.65f),new Vector4(1.48f,.98f,.39f,.49f),new Vector4(2.35f,.69f,.25f,.10f),new Vector4(2.69f,.40f,.13f,-.04f)},dark);
            for(int side=-1;side<=1;side+=2)
            {
                Box("Angled sensor glass",model,new Vector3(side*.48f,.31f,2.29f),new Vector3(.66f,.29f,.08f),sensor,new Vector3(28,side*22,0));
                Box("Side armor rail",model,new Vector3(side*1.32f,.11f,.05f),new Vector3(.18f,.49f,2.50f),armor,new Vector3(0,0,side*12));
                Tube("Engine nacelle",model,new Vector3(side*1.08f,.77f,-.69f),.87f,1.73f,armor);
                Tube("Engine intake",model,new Vector3(side*1.08f,.77f,.19f),.68f,.12f,dark);
                Tube("Engine exhaust",model,new Vector3(side*1.08f,.77f,-1.62f),.68f,.26f,dark);
                Box("Rocket wing",model,new Vector3(side*1.57f,-.22f,.05f),new Vector3(1.25f,.19f,1.2f),armor);
                Tube("Rocket pod",model,new Vector3(side*1.98f,-.34f,.25f),1.0f,1.72f,dark);
                Tube("Pod face",model,new Vector3(side*1.98f,-.34f,1.13f),.97f,.11f,edge);
                for(int i=0;i<6;i++)
                {
                    float a=i*Mathf.PI/3f;Tube("Rocket tube",model,new Vector3(side*1.98f+Mathf.Cos(a)*.28f,-.34f+Mathf.Sin(a)*.28f,1.20f),.22f,.1f,dark);
                    Tube("Rocket tip",model,new Vector3(side*1.98f+Mathf.Cos(a)*.28f,-.34f+Mathf.Sin(a)*.28f,1.26f),.13f,.05f,amber);
                }
                Box("Skid",model,new Vector3(side*.98f,-1.30f,.08f),new Vector3(.18f,.17f,3.65f),dark);
                for(int i=0;i<2;i++)Box("Skid mount",model,new Vector3(side*.85f,-1.02f,i==0?-.92f:1.12f),new Vector3(.13f,.62f,.20f),edge,new Vector3(0,0,side*20));
                Box("Navigation light",model,new Vector3(side*2.35f,-.35f,.6f),new Vector3(.13f,.19f,.24f),side<0?sensor:amber);
                for(int i=0;i<4;i++)Box("Vent",model,new Vector3(side*1.36f,.25f,-1.02f+i*.21f),new Vector3(.06f,.28f,.095f),dark,new Vector3(0,0,side*10));
            }
            FacetedHull("Tail boom",model,new[]{new Vector4(-5.65f,.17f,.24f,.62f),new Vector4(-4.75f,.26f,.31f,.39f),new Vector4(-3.2f,.36f,.33f,.25f),new Vector4(-1.7f,.69f,.51f,.12f)},armor);
            Box("Tail fin",model,new Vector3(0,.94f,-5.24f),new Vector3(.22f,1.05f,.75f),armor,new Vector3(-19,0,0));
            Box("Tail stabilizer",model,new Vector3(0,.43f,-4.58f),new Vector3(1.95f,.13f,.65f),armor);
            var tail=Node("Tail rotor X",model,new Vector3(.25f,.92f,-5.38f));
            Part("Tail hub",tail,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.32f,.13f,.32f),edge,new Vector3(0,0,90));
            for(int i=0;i<3;i++){var pivot=Node("Tail blade pivot",tail,Vector3.zero);pivot.localEulerAngles=new Vector3(i*120,0,0);Box("Tail blade",pivot,new Vector3(0,.45f,0),new Vector3(.065f,.83f,.15f),rotor);}
            Part("Main rotor mast",model,PrimitiveType.Cylinder,new Vector3(0,1.17f,-.35f),new Vector3(.29f,.43f,.29f),edge);
            var main=Node("Main rotor Y",model,new Vector3(0,1.65f,-.35f));Part("Main hub",main,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.61f,.15f,.61f),dark);
            for(int i=0;i<4;i++)
            {
                var pivot=Node("Rotor blade pivot",main,Vector3.zero);pivot.localEulerAngles=new Vector3(0,i*90f,0);
                Box("Blade root",pivot,new Vector3(0,0,.48f),new Vector3(.30f,.10f,.83f),edge);
                Box("Rotor blade",pivot,new Vector3(-.06f,.015f,2.55f),new Vector3(.38f,.065f,3.65f),rotor,new Vector3(0,-2f,0));
                Box("Blade tip stripe",pivot,new Vector3(-.12f,.056f,4.11f),new Vector3(.38f,.026f,.22f),amber);
            }
            Box("Cooling core casing",model,new Vector3(0,-.63f,.17f),new Vector3(1.62f,.27f,1.42f),dark);
            for(int i=0;i<5;i++)Box("Cooling core light",model,new Vector3(-.56f+i*.28f,-.79f,.17f),new Vector3(.15f,.07f,1.07f),core);
            var glow=Node("Exposed recovery core",model,new Vector3(0,-.85f,.17f)).gameObject;glow.SetActive(false);
            var gun=Node("Gun pivot +Z",model,new Vector3(0,-.66f,1.76f));Box("Gun housing",gun,new Vector3(0,0,.15f),new Vector3(.52f,.40f,.58f),dark);
            for(int side=-1;side<=1;side+=2){Tube("Gun barrel",gun,new Vector3(side*.135f,0,.64f),.13f,.72f,edge);Tube("Muzzle shroud",gun,new Vector3(side*.135f,0,1.01f),.17f,.16f,dark);}
            var gunOrigin=Node("Gun muzzle",gun,new Vector3(0,0,1.14f));var rocketL=Node("Rocket left",model,new Vector3(-1.98f,-.34f,1.37f));var rocketR=Node("Rocket right",model,new Vector3(1.98f,-.34f,1.37f));
            var smokePS=FX(model,"Hull breach smoke",smoke,new Vector3(-.89f,.72f,-1.42f),new Vector3(-55,180,0),true,22,0,new Vector2(1.2f,2.5f),new Vector2(1.1f,2.5f),new Vector2(.65f,1.25f),new Color(.15f,.17f,.17f,.82f),25,.28f,-.15f);
            var firePS=FX(model,"Critical engine fire",hot,new Vector3(.95f,.55f,-1.36f),new Vector3(-50,180,0),true,35,0,new Vector2(.35f,.7f),new Vector2(1.3f,3f),new Vector2(.35f,.8f),new Color(1f,.44f,.13f,.9f),26,.18f,-.15f);
            FitFairings(model, Opaque(Shader.Find("Standard"), "Canopy", new Color(.115f,.245f,.265f), .48f));
            FitFlightHardware(model, helo);
            // Damage target is a child, NOT the visual root. Its deactivation/Destroy does not erase the crash model.
            Transform damage=Node("Damage target",rig,Vector3.zero);damage.gameObject.layer=7;
            foreach(string tag in UnityEditorInternal.InternalEditorUtility.tags)if(tag=="Enemy"){damage.tag="Enemy";break;}
            Solid(damage.gameObject,new Vector3(0,.0f,.19f),new Vector3(2.56f,1.72f,4.39f));
            Solid(damage.gameObject,new Vector3(0,.18f,2.16f),new Vector3(1.56f,1.02f,.9f));
            Solid(damage.gameObject,new Vector3(0,.33f,-3.65f),new Vector3(.66f,.72f,3.25f));
            Solid(damage.gameObject,new Vector3(-1.98f,-.34f,.25f),new Vector3(1.02f,1.02f,1.84f));
            Solid(damage.gameObject,new Vector3(1.98f,-.34f,.25f),new Vector3(1.02f,1.02f,1.84f));
            var structure=damage.gameObject.AddComponent<DestructibleEnemyStructure>();
            Transform aim=Node("Turret aim",damage,new Vector3(0,0,.15f)), mark=Node("Mark above rotor",damage,new Vector3(0,2.35f,-.35f));
            helo.damageTakenSound = Audio("ricochetextra2");
            var hs=new SerializedObject(structure);Float(hs,"maxHealth",helo.maxHealth);Bool(hs,"scaleHealthWithThreat",false);Float(hs,"xpReward",0f);Float(hs,"crateChance",0f);Bool(hs,"showWorldHealthBar",false);Ref(hs,"aimPoint",aim);Ref(hs,"markPoint",mark);Ref(hs,"compassIcon",icon);hs.ApplyModifiedPropertiesWithoutUndo();
            var weak=damage.gameObject.AddComponent<WeakpointZones>();var ws=new SerializedObject(weak);var zs=Property(ws,"zones");zs.arraySize=3;
            var sensorAnchor=Node("Sensor weakpoint",damage,new Vector3(0,.21f,2.19f));var coreAnchor=Node("Cooling weakpoint",damage,new Vector3(0,-.65f,.17f));var recovery=Node("Recovery weakpoint",damage,new Vector3(0,-.65f,.17f));
            Zone(zs,0,"Sensor cluster",sensorAnchor,new Vector3(1.55f,.7f,.95f),2f);Zone(zs,1,"Cooling core",coreAnchor,new Vector3(1.54f,.64f,1.45f),2f);Zone(zs,2,"Exposed recovery core",recovery,new Vector3(1.54f,.7f,1.45f),2.5f);ws.ApplyModifiedPropertiesWithoutUndo();recovery.gameObject.SetActive(false);
            var so=new SerializedObject(helo);Ref(so,"health",structure);Ref(so,"visualRig",rig);Ref(so,"mainRotor",main);Ref(so,"tailRotor",tail);Ref(so,"gunPivot",gun);Ref(so,"gunMuzzle",gunOrigin);Ref(so,"rocketLeft",rocketL);Ref(so,"rocketRight",rocketR);Ref(so,"damageSmoke",smokePS);Ref(so,"criticalFire",firePS);Ref(so,"recoveryWeakpoint",recovery.gameObject);Ref(so,"recoveryGlow",glow);
            Ref(so,"rocketPrefab",rocket);Ref(so,"rocketLaunchFX",launch);Ref(so,"rocketImpactFX",impact);Ref(so,"rocketInterceptFX",intercept);Ref(so,"groundMarkerMaterial",marker);Ref(so,"gunMuzzleFX",muzzle);Ref(so,"gunTracerMaterial",trail);Ref(so,"crashExplosionFX",impact);
            Ref(so,"rocketLaunchSound",Audio("MoonMortar_Launch","HELO_MoonLaunch_Fallback"));Ref(so,"rocketIncomingSound",Audio("MoonMortar_Incoming","HELO_MoonIncoming_Fallback"));Ref(so,"rocketImpactSound",Audio("MoonMortar_Impact","HELO_MoonImpact_Fallback"));Ref(so,"crashSound",Audio("MoonMortar_Impact","HELO_MoonImpact_Fallback"));
            Ref(so,"rotorLoop",Audio("HELO_RotorLoop"));Ref(so,"windupSound",Audio("HELO_GunWindup"));Ref(so,"gunSound",Audio("HELO_GunShot"));Ref(so,"interceptionSound",Audio("HELO_Intercept"));so.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root,folder+"/HELO.prefab");
        }
        finally{Object.DestroyImmediate(root);}
    }
}
#endif
