#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Creates persistent meshes, materials, editable prefabs, particle systems and assigned audio.</summary>
public static class DroneStationPrefabBuilder
{
    private static string folder;
    private static Mesh cube, bodyMesh, barrelMesh, lensMesh, ringMesh, baseMesh, capMesh, trimMesh, housingMesh, flashMesh, bandMesh;
    private static Material armor, armorLight, dark, amber, gunmetal, glow, ringMat, particles, spark, flash, tracer, dust, waveMat;
    [MenuItem("Tools/Combat FX/Create Drone Station Kit")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Shader standard=Shader.Find("Standard"), energy=Shader.Find("Custom/VehicularSlaughter/Buddy Energy"), ring=Shader.Find("Custom/VehicularSlaughter/Drone Station Ring");
        if (standard==null || energy==null || ring==null) { EditorUtility.DisplayDialog("Drone Station","Import the two supplied shaders first.","OK"); return; }
        string destination=EditorUtility.OpenFolderPanel("Select a folder inside Assets",Application.dataPath,"");
        if(string.IsNullOrEmpty(destination)) return;
        string absolute=Path.GetFullPath(destination).Replace('\\','/'), assets=Path.GetFullPath(Application.dataPath).Replace('\\','/');
        if (absolute!=assets && !absolute.StartsWith(assets+"/",System.StringComparison.Ordinal)) { EditorUtility.DisplayDialog("Drone Station","Choose a folder inside Assets.","OK");return; }
        string parent="Assets"+absolute.Substring(assets.Length);
        string guid=AssetDatabase.CreateFolder(parent,Path.GetFileName(AssetDatabase.GenerateUniqueAssetPath(parent+"/DroneStation_Generated")));
        folder=AssetDatabase.GUIDToAssetPath(guid);
        if (string.IsNullOrEmpty(folder)) { Debug.LogError("Could not create DroneStation_Generated folder."); return; }
        armor=Opaque("Chassis charcoal",new Color(.19f,.23f,.25f),.25f,.19f);
        armorLight=Opaque("Shell steel",new Color(.43f,.48f,.49f),.22f,.22f);
        dark=Opaque("Recesses",new Color(.055f,.071f,.077f),.18f,.12f);
        amber=Opaque("Caution amber",new Color(.86f,.42f,.075f),.04f,.18f);
        gunmetal=Opaque("Gun steel",new Color(.12f,.15f,.17f),.42f,.3f);
        glow=Opaque("Friendly emissive",new Color(.08f,.48f,.42f),.12f,.4f,new Color(.12f,2.7f,2.25f));
        ringMat=SaveMaterial(new Material(ring),"Capture radius");
        Texture2D soft=FXTexture("Buddy_SoftGlow"), streak=FXTexture("Buddy_Streak");
        particles=Energy(energy,"Cyan glow",new Color(.2f,2.6f,2.2f,1f),soft);
        spark=Energy(energy,"Energy streaks",new Color(.6f,2.8f,2.4f,1f),streak);
        flash=Energy(energy,"White hot muzzle",new Color(3.2f,2.15f,.7f,1f),soft);
        tracer=Energy(energy,"Warm tracer",new Color(2.7f,1.8f,.55f,1f),null);
        dust=Energy(energy,"Launch residual motes",new Color(.2f,.9f,.78f,.6f),soft);
        waveMat=Energy(energy,"Deployment shockwave",new Color(.25f,2.8f,2.2f,1f),null);
        cube=BoxMesh();
        bodyMesh=Lathe("Buddy faceted spherical armor",12,new[]{new Vector2(0f,-.45f),new Vector2(.27f,-.36f),new Vector2(.395f,-.22f),new Vector2(.45f,-.035f),new Vector2(.43f,.15f),new Vector2(.31f,.32f),new Vector2(.16f,.425f),new Vector2(0f,.45f)});
        bandMesh=Lathe("Twelve sided hull seam",12,new[]{new Vector2(.96f,-.5f),new Vector2(1f,-.28f),new Vector2(1f,.28f),new Vector2(.96f,.5f)});
        barrelMesh=Lathe("Short bevel tube",10,new[]{new Vector2(.78f,-.5f),new Vector2(1f,-.32f),new Vector2(1f,.32f),new Vector2(.78f,.5f)});
        housingMesh=Lathe("Tapered recessed weapon mantlet",8,new[]{new Vector2(.88f,-.5f),new Vector2(1f,-.15f),new Vector2(.73f,.5f)});
        lensMesh=Lathe("Faceted convex optical lens",12,new[]{new Vector2(.93f,-.5f),new Vector2(1f,-.18f),new Vector2(.72f,.42f),new Vector2(0f,.5f)});
        baseMesh=Lathe("Octagonal beveled station base",8,new[]{new Vector2(1.12f,0f),new Vector2(1.43f,.09f),new Vector2(1.43f,.34f),new Vector2(1.17f,.52f)});
        capMesh=Lathe("Octagonal raised center deck",8,new[]{new Vector2(.89f,0f),new Vector2(.94f,.06f),new Vector2(.87f,.17f)});
        trimMesh=Lathe("Beveled mechanical flange",8,new[]{new Vector2(.88f,-.5f),new Vector2(1f,-.29f),new Vector2(1f,.29f),new Vector2(.88f,.5f)});
        ringMesh=RingMesh("Deployment wave annulus",.90f,1f,64);
        flashMesh=FlashMesh();
        GameObject launch=BuildLaunchFX(), dissolve=BuildDissolveFX();
        GameObject buddy=BuildBuddy(dissolve);
        GameObject station=BuildStation(buddy,launch);
        AssetDatabase.SaveAssets();AssetDatabase.Refresh();Selection.activeObject=station;EditorGUIUtility.PingObject(station);
        Debug.Log("Drone Station kit created at "+folder+". Assign Drone_Station.prefab to HordeManager > Drone Station POIs. Check beacon material and shot/obstacle masks.",station);
    }
    private static Material Opaque(string name,Color color,float metallic,float smoothness,Color emission=default(Color))
    {
        var m=new Material(Shader.Find("Standard"));m.color=color;m.SetFloat("_Metallic",metallic);m.SetFloat("_Glossiness",smoothness);
        if(emission.maxColorComponent>0f) { m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emission);m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None; }
        return SaveMaterial(m,name);
    }
    private static Material Energy(Shader shader,string name,Color tint,Texture2D tex)
    { var m=new Material(shader);m.SetColor("_Tint",tint);if(tex!=null)m.SetTexture("_MainTex",tex);return SaveMaterial(m,name); }
    private static Material SaveMaterial(Material m,string name) { m.name=name;AssetDatabase.CreateAsset(m,folder+"/"+name+".mat");return m; }
    private static Mesh SaveMesh(string name,List<Vector3> v,List<int> t,List<Vector2> uv)
    { var m=new Mesh {name=name};m.SetVertices(v);m.SetTriangles(t,0);m.SetUVs(0,uv);m.RecalculateNormals();m.RecalculateBounds();AssetDatabase.CreateAsset(m,folder+"/"+name+".asset");return m; }
    private static void Triangle(List<Vector3> v,List<int> t,List<Vector2> uv,Vector3 a,Vector3 b,Vector3 c)
    { if(Vector3.Cross(b-a,c-a).sqrMagnitude<.000000001f)return;int n=v.Count;v.Add(a);v.Add(b);v.Add(c);uv.Add(Vector2.zero);uv.Add(Vector2.right);uv.Add(Vector2.up);t.Add(n);t.Add(n+1);t.Add(n+2); }
    private static void Quad(List<Vector3> v,List<int> t,List<Vector2> uv,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
    { int n=v.Count;v.Add(a);v.Add(b);v.Add(c);v.Add(d);uv.Add(Vector2.zero);uv.Add(Vector2.right);uv.Add(Vector2.one);uv.Add(Vector2.up);t.Add(n);t.Add(n+1);t.Add(n+2);t.Add(n);t.Add(n+2);t.Add(n+3); }
    private static Vector3 Point(Vector2 profile,float angle) => new Vector3(Mathf.Sin(angle)*profile.x,profile.y,Mathf.Cos(angle)*profile.x);
    private static Mesh Lathe(string name,int sides,Vector2[] profile)
    {
        var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
        for(int i=0;i<sides;i++)
        {
            float a=(i+.5f)*Mathf.PI*2f/sides,b=(i+1.5f)*Mathf.PI*2f/sides;
            for(int j=0;j<profile.Length-1;j++)
            {
                Vector3 p=Point(profile[j],a),q=Point(profile[j],b),r=Point(profile[j+1],b),s=Point(profile[j+1],a);
                if(profile[j].x<.0001f)Triangle(v,t,uv,p,r,s);
                else if(profile[j+1].x<.0001f)Triangle(v,t,uv,p,q,r);
                else Quad(v,t,uv,p,q,r,s);
            }
            Triangle(v,t,uv,new Vector3(0,profile[0].y,0),Point(profile[0],b),Point(profile[0],a));
            int last=profile.Length-1;Triangle(v,t,uv,new Vector3(0,profile[last].y,0),Point(profile[last],a),Point(profile[last],b));
        }
        return SaveMesh(name,v,t,uv);
    }
    private static Mesh BoxMesh()
    {
        var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
        Vector3[] normals={Vector3.forward,Vector3.back,Vector3.right,Vector3.left,Vector3.up,Vector3.down};
        foreach(Vector3 n in normals)
        {
            Vector3 a=Vector3.Cross(Mathf.Abs(n.y)>.9f?Vector3.forward:Vector3.up,n).normalized*.5f,b=Vector3.Cross(n,a)*.5f,c=n*.5f;
            Quad(v,t,uv,c-a-b,c+a-b,c+a+b,c-a+b);
        }
        return SaveMesh("Unit hard surface panel",v,t,uv);
    }
    private static Mesh RingMesh(string name,float inner,float outer,int sides)
    {
        var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
        for(int i=0;i<sides;i++)
        { float a=i*Mathf.PI*2f/sides,b=(i+1)*Mathf.PI*2f/sides;Vector3 x=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a)),y=new Vector3(Mathf.Sin(b),0,Mathf.Cos(b));Quad(v,t,uv,x*inner,x*outer,y*outer,y*inner); }
        return SaveMesh(name,v,t,uv);
    }
    private static Mesh FlashMesh()
    {
        var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
        // Two crossed, tapered-looking quads. Soft texture supplies the falloff.
        Quad(v,t,uv,new Vector3(-.12f,0,-.045f),new Vector3(.12f,0,-.045f),new Vector3(.10f,0,.4f),new Vector3(-.10f,0,.4f));
        Quad(v,t,uv,new Vector3(0,-.12f,-.045f),new Vector3(0,.12f,-.045f),new Vector3(0,.10f,.4f),new Vector3(0,-.10f,.4f));
        return SaveMesh("Crossed muzzle flare",v,t,uv);
    }
    private static Transform Child(Transform p,string name,Vector3 pos)
    { var g=new GameObject(name);g.transform.SetParent(p,false);g.transform.localPosition=pos;return g.transform; }
    private static MeshRenderer MeshPart(Transform p,string name,Mesh mesh,Material mat,Vector3 pos,Vector3 scale,Quaternion rot)
    {
        Transform child=Child(p,name,pos);child.localScale=scale;child.localRotation=rot;
        child.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var r=child.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
        if(mat.shader.name.Contains("Buddy Energy")||mat==ringMat){r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;}
        return r;
    }
    private static MeshRenderer Box(Transform p,string name,Material mat,Vector3 pos,Vector3 scale,Quaternion? rot=null)
    { return MeshPart(p,name,cube,mat,pos,scale,rot??Quaternion.identity); }
    private static MeshRenderer Disc(Transform p,string name,Mesh mesh,Material mat,Vector3 pos,float radius,float length,Quaternion rot)
    { return MeshPart(p,name,mesh,mat,pos,new Vector3(radius,length,radius),rot); }
    private static MeshRenderer Beam(Transform p,string name,Material mat,Vector3 a,Vector3 b,float width,float depth)
    { Vector3 d=b-a;return Box(p,name,mat,(a+b)*.5f,new Vector3(width,d.magnitude,depth),Quaternion.FromToRotation(Vector3.up,d.normalized)); }
    private static ParticleSystem Particles(Transform p,string name,Material mat,int count,Vector2 life,Vector2 speed,Vector2 size,float radius,bool loop=false)
    {
        var ps=Child(p,name,Vector3.zero).gameObject.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var m=ps.main;m.duration=loop?2f:1f;m.loop=loop;m.playOnAwake=true;m.startLifetime=new ParticleSystem.MinMaxCurve(life.x,life.y);m.startSpeed=new ParticleSystem.MinMaxCurve(speed.x,speed.y);m.startSize=new ParticleSystem.MinMaxCurve(size.x,size.y);m.startColor=Color.white;m.maxParticles=Mathf.Max(24,count*3);m.simulationSpace=ParticleSystemSimulationSpace.World;
        var shape=ps.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=radius;shape.radiusThickness=1f;
        var em=ps.emission;em.enabled=true;em.rateOverTime=loop?count:0f;if(!loop)em.SetBursts(new[]{new ParticleSystem.Burst(0f,(short)count)});
        var r=ps.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        r.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
        var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0f),new GradientColorKey(new Color(.35f,.85f,.8f),1f)},new[]{new GradientAlphaKey(1f,0f),new GradientAlphaKey(.85f,.2f),new GradientAlphaKey(0f,1f)});
        var col=ps.colorOverLifetime;col.enabled=true;col.color=g;
        var sol=ps.sizeOverLifetime;sol.enabled=true;sol.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(new Keyframe(0f,.8f),new Keyframe(.18f,1f),new Keyframe(1f,0f)));
        return ps;
    }
    private static void Cone(ParticleSystem ps,float angle,float radius,Quaternion rotation)
    { var s=ps.shape;s.shapeType=ParticleSystemShapeType.Cone;s.angle=angle;s.radius=radius;s.rotation=rotation.eulerAngles; }
    private static void Stretch(ParticleSystem ps,float length,float velocity)
    { var r=ps.GetComponent<ParticleSystemRenderer>();r.renderMode=ParticleSystemRenderMode.Stretch;r.lengthScale=length;r.velocityScale=velocity; }
    private static AudioSource Loop(Transform root,string name,string clip,float volume,float maxDistance)
    {
        var a=Child(root,name,Vector3.zero).gameObject.AddComponent<AudioSource>();a.clip=FindExact<AudioClip>(clip,"AudioClip");a.loop=true;a.playOnAwake=false;a.spatialBlend=1f;a.dopplerLevel=0f;a.rolloffMode=AudioRolloffMode.Logarithmic;a.minDistance=2f;a.maxDistance=maxDistance;a.volume=volume;return a;
    }
    private static GameObject BuildLaunchFX()
    {
        var g=new GameObject("Buddy_DeploymentFX");try
        {
            var flare=Particles(g.transform,"01 Core bloom",particles,3,new Vector2(.22f,.36f),Vector2.zero,new Vector2(3.2f,5.1f),.025f);flare.transform.localPosition=Vector3.up*.6f;
            var jet=Particles(g.transform,"02 Vertical launch jets",spark,44,new Vector2(.3f,.7f),new Vector2(5f,14f),new Vector2(.09f,.23f),.2f);Cone(jet,16f,.65f,Quaternion.Euler(-90f,0,0));Stretch(jet,3.8f,.18f);
            var sparks=Particles(g.transform,"03 Radial sparks",spark,56,new Vector2(.25f,.65f),new Vector2(5f,13f),new Vector2(.1f,.25f),.3f);Stretch(sparks,2.7f,.12f);
            var motes=Particles(g.transform,"04 Residual light motes",dust,32,new Vector2(.6f,1.5f),new Vector2(.6f,3.5f),new Vector2(.18f,.42f),.7f);motes.transform.localPosition=Vector3.up*.3f;
            MeshRenderer wave1=MeshPart(g.transform,"05 Launch shockwave",ringMesh,waveMat,Vector3.up*.1f,Vector3.one,Quaternion.identity), wave2=MeshPart(g.transform,"06 Echo shockwave",ringMesh,waveMat,Vector3.up*.17f,Vector3.one,Quaternion.identity);wave1.enabled=false;wave2.enabled=false;
            Light l=Child(g.transform,"07 Deployment flash",Vector3.up).gameObject.AddComponent<Light>();l.type=LightType.Point;l.color=new Color(.18f,1f,.85f);l.range=9f;l.intensity=5f;l.shadows=LightShadows.None;
            var burst=g.AddComponent<BuddyDeploymentBurst>();var so=new SerializedObject(burst);Array(so,"waveRenderers",new Object[]{wave1,wave2});Set(so,"flash",l);so.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(g,folder+"/Buddy_DeploymentFX.prefab");
        }finally{Object.DestroyImmediate(g);}
    }
    private static GameObject BuildDissolveFX()
    {
        var g=new GameObject("Buddy_ShutdownFX");try
        {
            var core=Particles(g.transform,"Shutdown flash",particles,2,new Vector2(.18f,.3f),Vector2.zero,new Vector2(1.4f,2f),.05f);
            var shards=Particles(g.transform,"Dissolving motes",particles,36,new Vector2(.45f,1.2f),new Vector2(.5f,2.7f),new Vector2(.07f,.2f),.4f);Cone(shards,45f,.35f,Quaternion.Euler(-90f,0,0));
            var sparks=Particles(g.transform,"Shutdown sparks",spark,14,new Vector2(.15f,.45f),new Vector2(2f,5f),new Vector2(.06f,.14f),.18f);Stretch(sparks,2f,.1f);
            return PrefabUtility.SaveAsPrefabAsset(g,folder+"/Buddy_ShutdownFX.prefab");
        }finally{Object.DestroyImmediate(g);}
    }
    private static GameObject BuildBuddy(GameObject dissolve)
    {
        var g=new GameObject("BuddyBot");try
        {
            var visual=Child(g.transform,"Visual — integrated spherical turret",Vector3.zero);var lights=new List<Object>();
            MeshPart(visual,"Faceted spherical hull",bodyMesh,armorLight,Vector3.zero,Vector3.one,Quaternion.identity);
            // Horizontal dark armor seam, rear shell and small side housings.
            Disc(visual,"Equatorial armored band",bandMesh,armor,Vector3.down*.035f,.466f,.12f,Quaternion.identity);
            Disc(visual,"Upper armor cap",trimMesh,armor,Vector3.up*.36f,.225f,.09f,Quaternion.identity);
            Quaternion front=Quaternion.Euler(90f,0,0); // local +Y points along forward +Z
            // The optic is inset in the front hemisphere, rather than a separate camera block.
            Disc(visual,"Optic recessed socket",housingMesh,dark,new Vector3(0,.105f,.384f),.183f,.135f,front);
            Disc(visual,"Optic metal rim",barrelMesh,gunmetal,new Vector3(0,.105f,.455f),.146f,.045f,front);
            lights.Add(Disc(visual,"Cyan optical lens",lensMesh,glow,new Vector3(0,.105f,.477f),.112f,.035f,front));
            // Cannon exits the lower front face through a short armored mantlet. The barrel is mostly recessed.
            Disc(visual,"Integrated cannon socket",housingMesh,armor,new Vector3(0,-.16f,.365f),.18f,.23f,front);
            Disc(visual,"Recessed gun aperture",housingMesh,dark,new Vector3(0,-.16f,.471f),.119f,.08f,front);
            Transform slide=Child(visual,"Recoil slide",new Vector3(0,-.16f,.45f));
            Disc(slide,"Compact barrel inside hull",barrelMesh,gunmetal,new Vector3(0,0,.065f),.082f,.19f,front);
            Disc(slide,"Beveled muzzle",barrelMesh,armor,new Vector3(0,0,.155f),.097f,.065f,front);
            Disc(slide,"Dark bore",lensMesh,dark,new Vector3(0,0,.187f),.058f,.01f,front);
            Transform muzzle=Child(slide,"Muzzle +Z",new Vector3(0,0,.20f));
            var flare=MeshPart(muzzle,"Muzzle flash",flashMesh,flash,Vector3.zero,Vector3.one,Quaternion.identity);flare.gameObject.SetActive(false);
            for(int i=0;i<2;i++)
            {
                float sign=i==0?-1f:1f;Quaternion side=Quaternion.Euler(0,0,-90f*sign);
                Disc(visual,"Side stabilizer socket "+i,trimMesh,dark,new Vector3(sign*.403f,-.015f,-.035f),.17f,.115f,side);
                Disc(visual,"Side armor plate "+i,trimMesh,armor,new Vector3(sign*.465f,-.015f,-.035f),.137f,.075f,side);
                Box(visual,"Amber identifier "+i,amber,new Vector3(sign*.42f,.142f,-.1f),new Vector3(.09f,.13f,.19f),Quaternion.Euler(0,0,-sign*18f));
                lights.Add(Box(visual,"Side status slit "+i,glow,new Vector3(sign*.49f,-.005f,-.04f),new Vector3(.025f,.039f,.145f)));
            }
            Disc(visual,"Underside thruster shroud",housingMesh,dark,Vector3.down*.373f,.19f,.15f,Quaternion.Euler(180f,0,0));
            lights.Add(Disc(visual,"Underside thruster core",lensMesh,glow,Vector3.down*.455f,.125f,.05f,Quaternion.Euler(180f,0,0)));
            Disc(visual,"Rear exhaust casing",housingMesh,armor,new Vector3(0,.02f,-.4f),.19f,.16f,Quaternion.Euler(-90f,0,0));
            lights.Add(Disc(visual,"Rear power light",lensMesh,glow,new Vector3(0,.02f,-.489f),.106f,.03f,Quaternion.Euler(-90f,0,0)));
            // Exhaust remains world-down while the spherical turret pitches to aim.
            var exhaust=Particles(g.transform,"Hover exhaust",particles,28,new Vector2(.18f,.38f),new Vector2(.8f,2.5f),new Vector2(.09f,.19f),.05f,true);exhaust.transform.localPosition=Vector3.down*.42f;Cone(exhaust,12f,.10f,Quaternion.Euler(90f,0,0));Stretch(exhaust,2f,.1f);
            var impact=Particles(g.transform,"Reusable bullet impact sparks",spark,8,new Vector2(.10f,.25f),new Vector2(2f,6f),new Vector2(.045f,.11f),.02f);Cone(impact,55f,.015f,Quaternion.identity);Stretch(impact,2.5f,.14f);var im=impact.main;im.playOnAwake=false;im.loop=false;var ie=impact.emission;ie.enabled=false;im.maxParticles=64;
            var line=Child(g.transform,"World space bullet tracer",Vector3.zero).gameObject.AddComponent<LineRenderer>();line.sharedMaterial=tracer;line.positionCount=2;line.useWorldSpace=true;line.startWidth=.042f;line.endWidth=.018f;line.startColor=Color.white;line.endColor=new Color(1f,.75f,.35f,.75f);line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;line.enabled=false;
            var audio=Loop(g.transform,"Hover hum","Buddy_HoverLoop",.18f,30f);
            var bot=g.AddComponent<BuddyBot>();var so=new SerializedObject(bot);Set(so,"visual",visual);Set(so,"barrelSlide",slide);Set(so,"muzzle",muzzle);Array(so,"friendlyLights",lights.ToArray());Set(so,"tracer",line);Set(so,"muzzleFlash",flare.gameObject);Set(so,"impactParticles",impact);Set(so,"dissolveEffect",dissolve);Set(so,"exhaust",exhaust);Set(so,"hoverLoop",audio);Set(so,"fireSound",FindExact<AudioClip>("Buddy_Fire","AudioClip"));Set(so,"warningSound",FindExact<AudioClip>("Buddy_Warning","AudioClip"));Set(so,"shutdownSound",FindExact<AudioClip>("Buddy_Shutdown","AudioClip"));so.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(g,folder+"/BuddyBot.prefab");
        }finally{Object.DestroyImmediate(g);}
    }
    private static GameObject BuildStation(GameObject buddyPrefab,GameObject launch)
    {
        var g=new GameObject("Drone_Station");try
        {
            Transform root=g.transform;var lights=new List<Object>();var arms=new List<Object>();
            MeshPart(root,"Octagonal armored pedestal",baseMesh,armor,Vector3.zero,Vector3.one,Quaternion.identity);
            MeshPart(root,"Raised central charging deck",capMesh,dark,Vector3.up*.50f,Vector3.one,Quaternion.identity);
            MeshPart(root,"Charging ring",ringMesh,glow,Vector3.up*.685f,new Vector3(.67f,1f,.67f),Quaternion.identity);
            lights.Add(Disc(root,"Charging emitter",lensMesh,glow,Vector3.up*.665f,.31f,.06f,Quaternion.identity));
            for(int i=0;i<8;i++)
            {
                float a=i*45f;Quaternion rot=Quaternion.Euler(0,a,0);Vector3 outDir=rot*Vector3.forward;
                Box(root,"Armor pad "+i,armorLight,outDir*1.25f+Vector3.up*.25f,new Vector3(.46f,.28f,.22f),rot);
                if(i%2==0)
                {
                    Box(root,"Recessed front status "+i,dark,outDir*1.375f+Vector3.up*.25f,new Vector3(.34f,.13f,.055f),rot);
                    lights.Add(Box(root,"Status lamp "+i,glow,outDir*1.41f+Vector3.up*.25f,new Vector3(.255f,.067f,.018f),rot));
                }
                else for(int j=0;j<3;j++)Box(root,"Caution stripe "+i+"."+j,amber,rot*new Vector3((j-1)*.12f,.525f,1.09f),new Vector3(.07f,.015f,.22f),rot*Quaternion.Euler(0,-23f,0));
            }
            for(int i=0;i<3;i++)
            {
                float a=30f+i*120f;Quaternion rotation=Quaternion.Euler(0,a,0);Vector3 direction=rotation*Vector3.forward;
                Transform arm=Child(root,"Docking prong "+(i+1),direction*1.02f+Vector3.up*.51f);arm.localRotation=rotation;arms.Add(arm);
                Disc(arm,"Hinge joint",trimMesh,dark,Vector3.up*.035f,.18f,.13f,Quaternion.identity);
                Vector3 p0=new Vector3(0,.08f,0),p1=new Vector3(0,.57f,.10f),p2=new Vector3(0,1.18f,-.27f);
                Beam(arm,"Lower armored arm",armor,p0,p1,.27f,.25f);Beam(arm,"Upper tapered arm",armorLight,p1,p2,.25f,.22f);
                Beam(arm,"Recessed energy rail",dark,p1+new Vector3(0,0,.115f),p2+new Vector3(0,0,.115f),.13f,.052f);
                lights.Add(Beam(arm,"Cyan power strip",glow,p1+new Vector3(0,.06f,.15f),p2+new Vector3(0,-.06f,.15f),.065f,.025f));
                Box(arm,"Amber docking jaw",amber,p2+new Vector3(0,.015f,-.055f),new Vector3(.26f,.16f,.25f),Quaternion.Euler(-30f,0,0));
            }
            BuddyBot buddy=buddyPrefab.GetComponent<BuddyBot>();
            GameObject docked=Object.Instantiate(buddy.VisualRoot.gameObject,root,false);docked.name="Dormant BuddyBot (visual only)";docked.transform.localPosition=Vector3.up*1.20f;docked.transform.localRotation=Quaternion.identity;
            foreach(MeshRenderer r in docked.GetComponentsInChildren<MeshRenderer>(true))if(r.sharedMaterial==glow)lights.Add(r);
            Transform ring=Child(root,"Terrain conforming capture progress",Vector3.zero);var mf=ring.gameObject.AddComponent<MeshFilter>();mf.sharedMesh=ringMesh;var mr=ring.gameObject.AddComponent<MeshRenderer>();mr.sharedMaterial=ringMat;mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;mr.lightProbeUsage=LightProbeUsage.Off;mr.reflectionProbeUsage=ReflectionProbeUsage.Off;
            Transform textRoot=Child(root,"Billboard capture status",Vector3.up*2.35f);var text=textRoot.gameObject.AddComponent<TextMeshPro>();text.text="DRONE STATION\nHOLD THE AREA";text.alignment=TextAlignmentOptions.Center;text.fontSize=2.7f;text.enableWordWrapping=false;text.rectTransform.sizeDelta=new Vector2(8f,2f);text.color=new Color(1f,.83f,.48f);text.fontStyle=FontStyles.Bold;text.richText=false;
            var charge=Particles(root,"Charging field motes",particles,20,new Vector2(.45f,1f),new Vector2(.6f,1.7f),new Vector2(.08f,.18f),.55f,true);charge.transform.localPosition=Vector3.up*.63f;Cone(charge,18f,.55f,Quaternion.Euler(-90f,0,0));var cm=charge.main;cm.playOnAwake=false;
            var high=Particles(root,"Final charge rising streaks",spark,32,new Vector2(.2f,.5f),new Vector2(2.5f,5.5f),new Vector2(.07f,.14f),.6f,true);high.transform.localPosition=Vector3.up*.66f;Cone(high,12f,.6f,Quaternion.Euler(-90f,0,0));Stretch(high,2.2f,.12f);var hm=high.main;hm.playOnAwake=false;
            var beacon=Child(root,"Loot beacon",Vector3.zero).gameObject.AddComponent<CrateBeacon>();var bs=new SerializedObject(beacon);bs.FindProperty("tint").colorValue=new Color(.22f,.87f,1f,.75f);bs.FindProperty("height").floatValue=14f;bs.FindProperty("width").floatValue=1.05f;Material beam=FindBeaconMaterial();Set(bs,"beaconMaterial",beam);bs.ApplyModifiedPropertiesWithoutUndo();if(beam==null)Debug.LogWarning("Drone Station: assign the existing beacon material on Loot beacon child.");
            var compass=g.AddComponent<HUDCompassMarker>();compass.icon=FindIcon();compass.tint=new Color(.32f,.92f,1f);compass.priority=18;compass.maximumDistance=0f;
            var loop=Loop(root,"Charging audio","Buddy_ChargeLoop",0f,65f);
            var station=g.AddComponent<DroneStation>();var so=new SerializedObject(station);Set(so,"buddyPrefab",buddy);Set(so,"dockedDrone",docked.transform);Array(so,"dockingArms",arms.ToArray());Array(so,"statusLights",lights.ToArray());Set(so,"groundRing",mf);Set(so,"groundRingRenderer",mr);Set(so,"statusText",text);Set(so,"chargeParticles",charge);Set(so,"finalChargeParticles",high);Set(so,"launchEffect",launch);Set(so,"beacon",beacon);Set(so,"compassMarker",compass);Set(so,"chargingLoop",loop);Set(so,"activationSound",FindExact<AudioClip>("Buddy_Activate","AudioClip"));Set(so,"milestoneSound",FindExact<AudioClip>("Buddy_Milestone","AudioClip"));Set(so,"deploymentSound",FindExact<AudioClip>("Buddy_Deploy","AudioClip"));so.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(g,folder+"/Drone_Station.prefab");
        }finally{Object.DestroyImmediate(g);}
    }
    private static void Set(SerializedObject so,string field,Object obj) { so.FindProperty(field).objectReferenceValue=obj; }
    private static void Array(SerializedObject so,string field,Object[] values)
    { var p=so.FindProperty(field);p.arraySize=values.Length;for(int i=0;i<values.Length;i++)p.GetArrayElementAtIndex(i).objectReferenceValue=values[i]; }
    private static T FindExact<T>(string name,string type) where T:Object
    { foreach(string guid in AssetDatabase.FindAssets(name+" t:"+type)){string p=AssetDatabase.GUIDToAssetPath(guid);if(Path.GetFileNameWithoutExtension(p)==name){var obj=AssetDatabase.LoadAssetAtPath<T>(p);if(obj!=null)return obj;}}return null; }
    private static Texture2D FXTexture(string name)
    {
        Texture2D tex=FindExact<Texture2D>(name,"Texture2D");if(tex==null)return null;
        string path=AssetDatabase.GetAssetPath(tex);var importer=AssetImporter.GetAtPath(path) as TextureImporter;
        if(importer!=null)
        {
            importer.alphaIsTransparency=true;importer.mipmapEnabled=false;importer.wrapMode=TextureWrapMode.Clamp;
            importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    private static Material FindBeaconMaterial()
    { foreach(string guid in AssetDatabase.FindAssets("t:Prefab")){var g=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));if(g==null)continue;var b=g.GetComponentInChildren<CrateBeacon>(true);if(b==null)continue;var p=new SerializedObject(b).FindProperty("beaconMaterial");if(p!=null&&p.objectReferenceValue is Material m)return m;}return null; }
    private static Sprite FindIcon()
    {
        foreach(string guid in AssetDatabase.FindAssets("Drone_Station_Compass t:Texture2D"))
        {
            string p=AssetDatabase.GUIDToAssetPath(guid);if(Path.GetFileNameWithoutExtension(p)!="Drone_Station_Compass")continue;
            var importer=AssetImporter.GetAtPath(p) as TextureImporter;
            if(importer!=null && importer.textureType!=TextureImporterType.Sprite){importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;importer.alphaIsTransparency=true;importer.mipmapEnabled=false;importer.SaveAndReimport();}
            return AssetDatabase.LoadAssetAtPath<Sprite>(p);
        }
        return null;
    }
}
#endif
