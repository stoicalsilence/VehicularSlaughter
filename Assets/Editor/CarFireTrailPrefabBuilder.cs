using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class CarFireTrailPrefabBuilder
{
    [MenuItem("Tools/Combat FX/Create Car Fire Trail Prefab")]
    private static void Create()
    {
        string path = EditorUtility.SaveFilePanelInProject("Save fire patch prefab", "CarFirePatch", "prefab", "Choose a location for the prefab and its generated materials/textures.");
        if (string.IsNullOrEmpty(path)) return;
        GameObject prefab = Generate(path);
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
    }

    internal static GameObject Generate(string path)
    {
        Shader shader = Shader.Find("Custom/VehicularSlaughter/CarFireTrailParticle");
        if (shader == null || !shader.isSupported)
            throw new System.InvalidOperationException("Import CarFireTrailParticle.shader and resolve any shader errors first.");

        path = AssetDatabase.GenerateUniqueAssetPath(path);
        string folder = Path.GetDirectoryName(path).Replace('\\', '/');
        string stem = Path.GetFileNameWithoutExtension(path);
        GameObject root = null;
        try
        {
            Texture2D flame = Texture(folder, stem + "_Flame", 0);
            Texture2D smoke = Texture(folder, stem + "_Smoke", 1);
            Texture2D glow = Texture(folder, stem + "_Glow", 2);
            Material flameMat = Mat(folder, stem + "_Flame", shader, flame, 1.65f, false);
            Material coreMat = Mat(folder, stem + "_Core", shader, flame, 2.2f, true);
            Material smokeMat = Mat(folder, stem + "_Smoke", shader, smoke, 1f, false);
            Material glowMat = Mat(folder, stem + "_Glow", shader, glow, 1.45f, true);
            root = new GameObject(stem);
            // Low broad orange flames, rooted in a circular patch.
            ParticleSystem outer = Setup(root, flameMat, 22f, .52f, .85f, .65f, 1.35f, .95f, 1.6f, .82f, 32);
            Fade(outer, new Color(1f,.47f,.07f), new Color(1f,.12f,.018f), .86f);
            Size(outer, .55f, 1f, .22f);
            // Bright inner tongues.
            ParticleSystem core = Child(root.transform, "01 - Hot inner flames", coreMat, 13f, .32f, .55f, .65f, 1.35f, .55f, .95f, .55f, 16);
            Fade(core, new Color(1f,.88f,.37f), new Color(1f,.3f,.04f), .75f);
            Size(core, .65f, 1f, .25f);
            // Sparse sparks rising above the burning strip.
            ParticleSystem embers = Child(root.transform, "02 - Rising embers", glowMat, 5f, .6f, 1.15f, 1.4f, 2.8f, .045f, .10f, .85f, 10);
            Fade(embers, new Color(1f,.85f,.24f), new Color(1f,.20f,.02f), .9f);
            Size(embers, 1f, .65f, 0f);
            var er = embers.GetComponent<ParticleSystemRenderer>();
            er.renderMode = ParticleSystemRenderMode.Stretch; er.lengthScale = 1.5f; er.velocityScale = .06f; er.cameraVelocityScale = 0f;
            // Restrained charcoal smoke so the trail doesn't obscure the entire horde.
            ParticleSystem soot = Child(root.transform, "03 - Charcoal smoke", smokeMat, 4f, .85f, 1.45f, .55f, 1f, .7f, 1.15f, .55f, 8);
            Fade(soot, new Color(.21f,.17f,.13f), new Color(.15f,.14f,.13f), .27f);
            Size(soot, .45f, .9f, 1.45f);
            var sm = soot.main; sm.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
            // Short initial bursts fill a patch before the continuous emission settles.
            Burst(outer, 9); Burst(core, 5); Burst(embers, 2);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (prefab == null) throw new System.InvalidOperationException("Could not save fire patch prefab.");
            AssetDatabase.SaveAssets();
            return prefab;
        }
        finally { if (root != null) Object.DestroyImmediate(root); }
    }
    private static ParticleSystem Child(Transform parent, string name, Material mat, float rate, float minLife, float maxLife,
        float minSpeed, float maxSpeed, float minSize, float maxSize, float radius, int max)
    {
        GameObject go = new GameObject(name); go.transform.SetParent(parent,false); go.transform.localPosition = Vector3.up * .05f;
        return Setup(go,mat,rate,minLife,maxLife,minSpeed,maxSpeed,minSize,maxSize,radius,max);
    }
    private static ParticleSystem Setup(GameObject go, Material mat, float rate, float minLife, float maxLife,
        float minSpeed, float maxSpeed, float minSize, float maxSize, float radius, int max)
    {
        ParticleSystem ps=go.AddComponent<ParticleSystem>(); ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main; main.duration=5f; main.loop=true; main.prewarm=false; main.playOnAwake=false;
        main.startLifetime=new ParticleSystem.MinMaxCurve(minLife,maxLife); main.startSpeed=new ParticleSystem.MinMaxCurve(minSpeed,maxSpeed);
        main.startSize=new ParticleSystem.MinMaxCurve(minSize,maxSize); main.startColor=Color.white; main.startRotation=0f;
        main.gravityModifier=0f; main.simulationSpace=ParticleSystemSimulationSpace.World; main.scalingMode=ParticleSystemScalingMode.Local;
        main.maxParticles=max; main.stopAction=ParticleSystemStopAction.None; main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
        var emission=ps.emission; emission.enabled=true; emission.rateOverTime=rate; emission.rateOverDistance=0f;
        var shape=ps.shape; shape.enabled=true; shape.shapeType=ParticleSystemShapeType.Cone; shape.angle=17f; shape.radius=radius; shape.radiusThickness=1f;
        shape.rotation=new Vector3(-90f,0f,0f);
        var renderer=ps.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial=mat;
        renderer.renderMode=ParticleSystemRenderMode.Billboard; renderer.alignment=ParticleSystemRenderSpace.View;
        renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
        return ps;
    }
    private static void Burst(ParticleSystem ps, short count)
    { var e=ps.emission; e.SetBursts(new [] { new ParticleSystem.Burst(0f,count) }); }
    private static void Fade(ParticleSystem ps, Color start, Color end, float alpha)
    {
        Gradient g=new Gradient();
        g.SetKeys(new [] {new GradientColorKey(start,0f),new GradientColorKey(start,.22f),new GradientColorKey(end,1f)},
            new [] {new GradientAlphaKey(.1f*alpha,0f),new GradientAlphaKey(alpha,.13f),new GradientAlphaKey(.72f*alpha,.62f),new GradientAlphaKey(0f,1f)});
        var m=ps.colorOverLifetime; m.enabled=true; m.color=new ParticleSystem.MinMaxGradient(g);
    }
    private static void Size(ParticleSystem ps, float a, float b, float c)
    { var m=ps.sizeOverLifetime; m.enabled=true; m.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(new Keyframe(0f,a),new Keyframe(.32f,b),new Keyframe(1f,c))); }
    private static Material Mat(string folder,string name,Shader shader,Texture2D texture,float intensity,bool additive)
    {
        var m=new Material(shader); m.SetTexture("_MainTex",texture); m.SetColor("_Tint",new Color(intensity,intensity,intensity,1f));
        m.SetFloat("_DstBlend",(float)(additive?BlendMode.One:BlendMode.OneMinusSrcAlpha)); m.SetFloat("_Additive",additive?1f:0f);
        AssetDatabase.CreateAsset(m,AssetDatabase.GenerateUniqueAssetPath(folder+"/"+name+".mat")); return m;
    }
    private static Texture2D Texture(string folder,string name,int type)
    {
        const int n=128; var tex=new Texture2D(n,n,TextureFormat.RGBA32,false,true); tex.name=name;
        tex.wrapMode=TextureWrapMode.Clamp; tex.filterMode=FilterMode.Bilinear;
        Color[] pixels=new Color[n*n];
        for(int y=0;y<n;y++) for(int x=0;x<n;x++)
        {
            float u=(x+.5f)/n*2f-1f, v=(y+.5f)/n*2f-1f, alpha;
            if(type==0)
            {
                // Tapered, torn tongue silhouette with a hot interior.
                float h=(v+1f)*.5f;
                float width=.72f*Mathf.Pow(Mathf.Max(0f,1f-h),.55f)+.05f;
                float bend=.14f*Mathf.Sin(h*8f)+.08f*Mathf.Sin(h*19f);
                float edge=1f-Mathf.Abs(u-bend)/width;
                float noise=Mathf.PerlinNoise(u*4.5f+7f,v*5.5f+9f);
                alpha=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(edge*2.7f+(noise-.5f)*.7f));
                alpha*=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(h*12f))*Mathf.SmoothStep(0f,1f,Mathf.Clamp01((1f-h)*9f));
            }
            else
            {
                float r=Mathf.Sqrt(u*u+v*v);
                alpha=Mathf.Pow(Mathf.Clamp01(1f-r),type==1?1.3f:2.4f);
                if(type==1) alpha*=.5f+.5f*Mathf.PerlinNoise(u*4f+3f,v*4f+7f);
            }
            // Force a transparent texture perimeter.
            alpha*=Mathf.Clamp01((1f-Mathf.Max(Mathf.Abs(u),Mathf.Abs(v)))*16f);
            pixels[y*n+x]=new Color(1f,1f,1f,alpha);
        }
        tex.SetPixels(pixels); tex.Apply(); AssetDatabase.CreateAsset(tex,AssetDatabase.GenerateUniqueAssetPath(folder+"/"+name+".asset")); return tex;
    }
}
