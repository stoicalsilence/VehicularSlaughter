#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class XPCrystalPrefabBuilder
{
    private static string folder;
    private static Material facet, ringMat, glowMat, streakMat, shardMat;
    private static Mesh coreMesh, shardMesh;
    [MenuItem("Tools/Combat FX/Create XP Crystal Kit")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Shader fac=Shader.Find("Custom/VehicularSlaughter/XP Crystal Facets"), energy=Shader.Find("Custom/VehicularSlaughter/XP Crystal Energy");
        if (fac==null || energy==null) { Debug.LogError("Import both XP Crystal shaders first."); return; }
        string chosen=EditorUtility.OpenFolderPanel("Choose an Assets folder for XP Crystal",Application.dataPath,"");
        if (string.IsNullOrEmpty(chosen)) return;
        string root=Path.GetFullPath(Application.dataPath).Replace('\\','/');
        chosen=Path.GetFullPath(chosen).Replace('\\','/');
        if (chosen!=root && !chosen.StartsWith(root+"/",StringComparison.OrdinalIgnoreCase)) { Debug.LogError("Choose a folder inside Assets."); return; }
        string parent="Assets"+chosen.Substring(root.Length);
        string path=AssetDatabase.GenerateUniqueAssetPath(parent+"/XP_Crystal_Generated");
        folder=AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent,Path.GetFileName(path)));
        if (string.IsNullOrEmpty(folder)) return;
        try
        {
            facet=Mat(fac,"Crystal_Facets",new Color(1.15f,1.6f,1.7f,1));
            ringMat=Mat(energy,"Crystal_Energy",new Color(.2f,2.4f,1.95f,.95f));
            glowMat=Mat(energy,"Crystal_SoftGlow",new Color(.2f,2.8f,2.3f,1f),SoftTexture());
            streakMat=Mat(energy,"Crystal_Streaks",new Color(.45f,2.5f,2.1f,1f),SoftTexture());
            shardMat=Mat(energy,"Crystal_Fragment",new Color(.35f,1.8f,1.6f,1f));
            coreMesh=CrystalMesh("Crystal_Core",6,.52f,.93f,.89f,.17f);
            shardMesh=CrystalMesh("Crystal_Shard",5,.15f,.31f,.23f,.06f);
            Mesh band=RingMesh("Crystal_OrbitRing",1.06f,.055f,64,3,.83f);
            Mesh inner=RingMesh("Crystal_OrbitRing_Thin",1.13f,.017f,64,3,.62f);
            Mesh wave=RingMesh("Crystal_Shockwave",1f,.075f,64,1,1f);
            GameObject fx=BuildBurst(wave);
            var prefab=BuildCrystal(band,inner,fx);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); Selection.activeObject=prefab; EditorGUIUtility.PingObject(prefab);
            Debug.Log("XP Crystal kit created: "+folder+". Assign XP_Crystal.prefab in HordeManager > XP Crystal POIs. Check beacon material and shot/mark layers.",prefab);
        }
        catch(Exception ex) { Debug.LogException(ex); }
    }
    private static Material Mat(Shader shader,string name,Color tint,Texture2D tex=null)
    {
        var m=new Material(shader); m.SetColor("_Tint",tint);
        if(tex!=null) m.SetTexture("_MainTex",tex);
        AssetDatabase.CreateAsset(m,folder+"/"+name+".mat");return m;
    }
    private static Texture2D SoftTexture()
    {
        var existing=AssetDatabase.LoadAssetAtPath<Texture2D>(folder+"/SoftGlow.asset");if(existing!=null)return existing;
        const int n=64; var tex=new Texture2D(n,n,TextureFormat.RGBA32,false);
        tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Bilinear;
        var pixels=new Color32[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float a=(x+.5f)*2f/n-1f,b=(y+.5f)*2f/n-1f;
            float r=Mathf.Sqrt(a*a+b*b);float v=Mathf.Pow(Mathf.Clamp01(1f-r),1.8f);
            pixels[y*n+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(v*255f));
        }
        tex.SetPixels32(pixels);tex.Apply();AssetDatabase.CreateAsset(tex,folder+"/SoftGlow.asset");return tex;
    }
    private static Mesh SaveMesh(string name,List<Vector3> vertices,List<int> indices,List<Color> colors,List<Vector2> uv)
    {
        var m=new Mesh{name=name};m.SetVertices(vertices);m.SetTriangles(indices,0);m.SetColors(colors);m.SetUVs(0,uv);
        m.RecalculateNormals();m.RecalculateBounds();AssetDatabase.CreateAsset(m,folder+"/"+name+".asset");return m;
    }
    private static Mesh CrystalMesh(string name,int sides,float radius,float top,float bottom,float belt)
    {
        var v=new List<Vector3>();var tri=new List<int>();var c=new List<Color>();var uv=new List<Vector2>();
        Color[] palette={new Color(.13f,.73f,.78f),new Color(.34f,.98f,.95f),new Color(.06f,.52f,.65f),new Color(.08f,.83f,.77f),new Color(.025f,.38f,.46f),new Color(.42f,1f,.98f)};
        for(int i=0;i<sides;i++)
        {
            float a=i*Mathf.PI*2f/sides,b=(i+1)*Mathf.PI*2f/sides;
            Vector3 lo=new Vector3(Mathf.Cos(a)*radius*.76f,-belt,Mathf.Sin(a)*radius*.76f);
            Vector3 ln=new Vector3(Mathf.Cos(b)*radius*.76f,-belt,Mathf.Sin(b)*radius*.76f);
            Vector3 hi=new Vector3(Mathf.Cos(a)*radius,belt,Mathf.Sin(a)*radius);
            Vector3 hn=new Vector3(Mathf.Cos(b)*radius,belt,Mathf.Sin(b)*radius);
            Color col=palette[i%palette.Length];
            Face(v,tri,c,uv,hi,Vector3.up*top,hn,col*1.05f);
            Face(v,tri,c,uv,lo,hi,hn,col);
            Face(v,tri,c,uv,lo,hn,ln,col);
            Face(v,tri,c,uv,ln,Vector3.down*bottom,lo,col*.75f);
        }
        return SaveMesh(name,v,tri,c,uv);
    }
    private static void Face(List<Vector3> v,List<int> t,List<Color> c,List<Vector2> uv,Vector3 a,Vector3 b,Vector3 d,Color col)
    {
        // Force outward winding; centroid test works for these convex facets.
        if(Vector3.Dot(Vector3.Cross(b-a,d-a),(a+b+d)/3f)<0f){Vector3 tmp=b;b=d;d=tmp;}
        int start=v.Count;v.Add(a);v.Add(b);v.Add(d);t.Add(start);t.Add(start+1);t.Add(start+2);
        col.a=1f;c.Add(col);c.Add(col);c.Add(col);uv.Add(Vector2.zero);uv.Add(Vector2.up);uv.Add(Vector2.one);
    }
    private static Mesh RingMesh(string name,float radius,float width,int segments,int arcs,float coverage)
    {
        var v=new List<Vector3>();var t=new List<int>();var c=new List<Color>();var uv=new List<Vector2>();
        int steps=Mathf.Max(3,segments/arcs);
        for(int arc=0;arc<arcs;arc++)
        for(int i=0;i<=steps;i++)
        {
            float a=(arc+i/(float)steps*coverage)*Mathf.PI*2f/arcs;
            Vector3 dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));int k=v.Count;
            v.Add(dir*(radius-width*.5f));v.Add(dir*(radius+width*.5f));c.Add(Color.white);c.Add(Color.white);
            uv.Add(new Vector2(i/(float)steps,0));uv.Add(new Vector2(i/(float)steps,1));
            if(i>0){t.Add(k-2);t.Add(k);t.Add(k-1);t.Add(k-1);t.Add(k);t.Add(k+1);}
        }
        return SaveMesh(name,v,t,c,uv);
    }
    private static Transform Child(Transform parent,string name,Vector3 pos)
    {
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=pos;return go.transform;
    }
    private static MeshRenderer MeshObject(Transform parent,string name,Mesh mesh,Material mat,Vector3 pos)
    {
        var t=Child(parent,name,pos);t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var mr=t.gameObject.AddComponent<MeshRenderer>();mr.sharedMaterial=mat;mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;
        mr.lightProbeUsage=LightProbeUsage.Off;mr.reflectionProbeUsage=ReflectionProbeUsage.Off;return mr;
    }
    private static void Fade(ParticleSystem ps,float peak=1f)
    {
        var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0f),new GradientColorKey(new Color(.2f,1f,.8f),1f)},
            new[]{new GradientAlphaKey(peak,0f),new GradientAlphaKey(peak,.18f),new GradientAlphaKey(0f,1f)});
        var col=ps.colorOverLifetime;col.enabled=true;col.color=g;
    }
    private static ParticleSystem Particles(Transform parent,string name,Material mat,int count,Vector2 life,Vector2 speed,Vector2 size,float radius,bool loop=false)
    {
        var child=Child(parent,name,Vector3.zero);var ps=child.gameObject.AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;main.loop=loop;main.playOnAwake=true;main.duration=loop?2f:1f;main.startLifetime=new ParticleSystem.MinMaxCurve(life.x,life.y);
        main.startSpeed=new ParticleSystem.MinMaxCurve(speed.x,speed.y);main.startSize=new ParticleSystem.MinMaxCurve(size.x,size.y);
        main.startColor=Color.white;main.maxParticles=Mathf.Max(12,count*3);main.simulationSpace=loop?ParticleSystemSimulationSpace.Local:ParticleSystemSimulationSpace.World;
        var shape=ps.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=radius;shape.radiusThickness=1f;
        var em=ps.emission;em.enabled=true;em.rateOverTime=loop?count:0f;if(!loop)em.SetBursts(new[]{new ParticleSystem.Burst(0f,(short)count)});
        var r=ps.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        r.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
        Fade(ps);return ps;
    }
    private static void Shrink(ParticleSystem ps,float start,float mid)
    {
        var s=ps.sizeOverLifetime;s.enabled=true;s.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(new Keyframe(0f,start),new Keyframe(.2f,mid),new Keyframe(1f,0f)));
    }
    private static GameObject BuildBurst(Mesh wave)
    {
        var go=new GameObject("XP_Crystal_ShatterFX");
        try
        {
            var flash=Particles(go.transform,"01 White-hot flash",glowMat,2,new Vector2(.18f,.24f),Vector2.zero,new Vector2(3.2f,4.7f),.02f);Shrink(flash,.3f,1f);
            var debris=Particles(go.transform,"02 Tumbling crystal fragments",shardMat,27,new Vector2(.65f,1.25f),new Vector2(4.5f,10f),new Vector2(.65f,1.6f),.16f);
            var dr=debris.GetComponent<ParticleSystemRenderer>();dr.renderMode=ParticleSystemRenderMode.Mesh;dr.mesh=shardMesh;
            var dm=debris.main;dm.gravityModifier=.8f;dm.startRotation3D=true;dm.startRotationX=new ParticleSystem.MinMaxCurve(0f,6.28f);dm.startRotationY=dm.startRotationX;dm.startRotationZ=dm.startRotationX;
            var rot=debris.rotationOverLifetime;rot.enabled=true;rot.separateAxes=true;rot.x=new ParticleSystem.MinMaxCurve(-6f,6f);rot.y=rot.x;rot.z=rot.x;Shrink(debris,1f,1f);
            var sparks=Particles(go.transform,"03 Radial luminous streaks",streakMat,52,new Vector2(.2f,.55f),new Vector2(8f,18f),new Vector2(.09f,.23f),.13f);
            var sr=sparks.GetComponent<ParticleSystemRenderer>();sr.renderMode=ParticleSystemRenderMode.Stretch;sr.lengthScale=2.7f;sr.velocityScale=.13f;Shrink(sparks,1f,1f);
            var motes=Particles(go.transform,"04 Lingering energy motes",glowMat,26,new Vector2(.6f,1.4f),new Vector2(1f,3.8f),new Vector2(.15f,.45f),.3f);Shrink(motes,.8f,1f);
            MeshRenderer a=MeshObject(go.transform,"05 Shock ring",wave,ringMat,Vector3.zero),b=MeshObject(go.transform,"06 Echo ring",wave,ringMat,Vector3.up*.08f);
            a.enabled=false;b.enabled=false;
            Light l=Child(go.transform,"07 Flash light",Vector3.zero).gameObject.AddComponent<Light>();l.type=LightType.Point;l.color=new Color(.18f,1f,.85f);l.range=7f;l.intensity=4.5f;l.shadows=LightShadows.None;
            var burst=go.AddComponent<XPCrystalBurst>();var so=new SerializedObject(burst);
            var waves=so.FindProperty("waves");waves.arraySize=2;waves.GetArrayElementAtIndex(0).objectReferenceValue=a;waves.GetArrayElementAtIndex(1).objectReferenceValue=b;
            so.FindProperty("flash").objectReferenceValue=l;so.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(go,folder+"/XP_Crystal_ShatterFX.prefab");
        }
        finally { Object.DestroyImmediate(go); }
    }
    private static GameObject BuildCrystal(Mesh band,Mesh inner,GameObject fx)
    {
        var go=new GameObject("XP_Crystal");
        try
        {
            // Default layer 0 usually participates in both weapon masks and car contacts. User can change it.
            var col=go.AddComponent<SphereCollider>();col.isTrigger=true;col.center=Vector3.up*1.27f;col.radius=.94f;
            var visual=Child(go.transform,"Floating visual",col.center);
            var core=MeshObject(visual,"Faceted core",coreMesh,facet,Vector3.zero).transform;
            var orbit=Child(visual,"Orbiting shards",Vector3.zero);
            for(int i=0;i<3;i++)
            {
                float a=i*Mathf.PI*2f/3f+.35f;var shard=MeshObject(orbit,"Shard "+(i+1),shardMesh,facet,
                    new Vector3(Mathf.Cos(a)*1.02f,i==0?.48f:i==1?-.3f:.08f,Mathf.Sin(a)*1.02f)).transform;
                shard.localRotation=Quaternion.Euler(12+i*17,i*100,25-i*18);shard.localScale=Vector3.one*(i==2?.78f:1f);
            }
            var ring=Child(visual,"Rotating energy ring",Vector3.zero);ring.localRotation=Quaternion.Euler(12f,0f,-9f);
            MeshObject(ring,"Main segmented ring",band,ringMat,Vector3.zero);MeshObject(ring,"Thin outer ring",inner,ringMat,Vector3.zero);
            var ambient=Particles(visual,"Idle sparkle motes",glowMat,8,new Vector2(.7f,1.5f),new Vector2(.12f,.45f),new Vector2(.08f,.19f),.7f,true);
            Shrink(ambient,.25f,1f);
            var aura=Particles(visual,"Soft core aura",glowMat,2,new Vector2(.9f,1.2f),Vector2.zero,new Vector2(1.65f,2.1f),.02f,true);Fade(aura,.18f);
            var crystal=go.AddComponent<XPCrystal>();var so=new SerializedObject(crystal);
            Set(so,"visual",visual);Set(so,"core",core);Set(so,"orbit",orbit);Set(so,"ring",ring);Set(so,"shatterPrefab",fx);Set(so,"xpTrailMaterial",Mat(Shader.Find("Custom/VehicularSlaughter/XP Crystal Energy"),"Crystal_XPTrail",new Color(.5f,2.0f,1.8f,1f)));
            Set(so,"shatterSound",FindExact<AudioClip>("XP_Crystal_Shatter","AudioClip"));so.ApplyModifiedPropertiesWithoutUndo();
            var beacon=go.AddComponent<CrateBeacon>();var bs=new SerializedObject(beacon);bs.FindProperty("tint").colorValue=new Color(.13f,1f,.86f,.75f);bs.FindProperty("height").floatValue=13f;bs.FindProperty("width").floatValue=.9f;
            Material beam=FindBeaconMaterial();Set(bs,"beaconMaterial",beam);bs.ApplyModifiedPropertiesWithoutUndo();
            if(beam==null)Debug.LogWarning("XP Crystal: assign your existing crate beacon material manually on the generated prefab.");
            var marker=go.AddComponent<HUDCompassMarker>();marker.icon=FindIcon();marker.tint=new Color(.3f,1f,.9f);marker.priority=12;marker.maximumDistance=0f;marker.trackingPoint=visual;
            return PrefabUtility.SaveAsPrefabAsset(go,folder+"/XP_Crystal.prefab");
        }
        finally { Object.DestroyImmediate(go); }
    }
    private static void Set(SerializedObject so,string field,Object value){so.FindProperty(field).objectReferenceValue=value;}
    private static T FindExact<T>(string name,string type) where T:Object
    {
        foreach(string guid in AssetDatabase.FindAssets(name+" t:"+type))
        { string p=AssetDatabase.GUIDToAssetPath(guid);if(Path.GetFileNameWithoutExtension(p)==name){var obj=AssetDatabase.LoadAssetAtPath<T>(p);if(obj!=null)return obj;} }
        return null;
    }
    private static Material FindBeaconMaterial()
    {
        foreach(string guid in AssetDatabase.FindAssets("t:Prefab"))
        {
            var go=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));if(go==null)continue;
            var beacon=go.GetComponentInChildren<CrateBeacon>(true);if(beacon==null)continue;
            var p=new SerializedObject(beacon).FindProperty("beaconMaterial");if(p!=null && p.objectReferenceValue is Material m)return m;
        }
        return null;
    }
    private static Sprite FindIcon()
    {
        foreach(string guid in AssetDatabase.FindAssets("XP_Crystal_Compass t:Texture2D"))
        {
            string p=AssetDatabase.GUIDToAssetPath(guid);if(Path.GetFileNameWithoutExtension(p)!="XP_Crystal_Compass")continue;
            var imp=AssetImporter.GetAtPath(p) as TextureImporter;
            if(imp!=null && imp.textureType!=TextureImporterType.Sprite){imp.textureType=TextureImporterType.Sprite;imp.spriteImportMode=SpriteImportMode.Single;imp.alphaIsTransparency=true;imp.mipmapEnabled=false;imp.SaveAndReimport();}
            return AssetDatabase.LoadAssetAtPath<Sprite>(p);
        }
        return null;
    }
}
#endif
