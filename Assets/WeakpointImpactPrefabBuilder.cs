#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Editor-only authoring tool. Generated prefab uses native ParticleSystems only.
public static class WeakpointImpactPrefabBuilder
{
    private const string ShaderName = "Custom/VehicularSlaughter/WeakpointImpactAdditive";
    private static readonly Color WhiteGold = new Color(1f, .94f, .68f, 1f);
    private static readonly Color Amber = new Color(1f, .63f, .15f, 1f);
    private static readonly Color Orange = new Color(1f, .28f, .055f, 1f);

    [MenuItem("Tools/Combat FX/Create Weakpoint Impact Prefab")]
    private static void Create()
    {
        Shader shader = Shader.Find(ShaderName);
        if (shader == null || !shader.isSupported)
        {
            EditorUtility.DisplayDialog("Weakpoint Impact", "Import WeakpointImpactAdditive.shader and resolve any shader errors first.", "OK");
            return;
        }
        string path = EditorUtility.SaveFilePanelInProject("Save weakpoint impact prefab", "WeakpointImpact_Gold", "prefab", "Choose any folder in Assets for the prefab and its generated materials/textures.");
        if (string.IsNullOrEmpty(path)) return;
        path = AssetDatabase.GenerateUniqueAssetPath(path);
        string folder = Path.GetDirectoryName(path).Replace('\\', '/');
        string stem = Path.GetFileNameWithoutExtension(path);
        GameObject root = null;
        try
        {
            Texture2D soft = CreateTexture(folder, stem + "_Soft", 0);
            Texture2D ring = CreateTexture(folder, stem + "_Ring", 1);
            Texture2D chip = CreateTexture(folder, stem + "_Chip", 2);
            Material flashMat = CreateMaterial(folder, stem + "_Flash", shader, soft, 2.6f);
            Material sparkMat = CreateMaterial(folder, stem + "_Sparks", shader, soft, 2.1f);
            Material ringMat = CreateMaterial(folder, stem + "_Ring", shader, ring, 1.65f);
            Material chipMat = CreateMaterial(folder, stem + "_Fragments", shader, chip, 1.55f);

            root = new GameObject(stem);
            // Root survives longer than every child and destroys the whole instance when finished.
            ParticleSystem glints = Setup(root, sparkMat, 5, .28f, .58f, .35f, 1.8f, .025f, .065f, .9f);
            SetCone(glints, 68f, .035f, .04f);
            SetGravity(glints, .12f);
            SetFade(glints, Amber, Orange, .65f);
            SetSize(glints, 1f, .65f, 0f);
            var rootMain = glints.main;
            rootMain.stopAction = ParticleSystemStopAction.Destroy;

            ParticleSystem flash = Child(root.transform, "01 - White-hot impact flash", flashMat, 1, .10f, .14f, 0f, 0f, .34f, .44f);
            SetFade(flash, WhiteGold, Amber, .95f);
            SetSize(flash, .75f, 1f, .25f);
            SetRotation(flash);

            ParticleSystem sparks = Child(root.transform, "02 - Directional gold sparks", sparkMat, 18, .16f, .35f, 3.5f, 8.5f, .025f, .058f);
            SetCone(sparks, 62f, .025f, 0f);
            SetGravity(sparks, .65f);
            SetFade(sparks, WhiteGold, Orange, 1f);
            SetSize(sparks, 1f, .9f, .12f);
            var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
            sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            sparkRenderer.lengthScale = 2.2f;
            sparkRenderer.velocityScale = .045f;
            sparkRenderer.cameraVelocityScale = 0f;

            ParticleSystem shock = Child(root.transform, "03 - Electrical pulse ring", ringMat, 1, .18f, .18f, 0f, 0f, .85f, .85f);
            SetFade(shock, WhiteGold, Amber, .68f);
            SetSize(shock, .15f, .72f, 1f);
            SetRotation(shock);

            ParticleSystem fragments = Child(root.transform, "04 - Hot metal fragments", chipMat, 6, .25f, .52f, 1.4f, 4.3f, .035f, .085f);
            SetCone(fragments, 75f, .035f, 0f);
            SetGravity(fragments, .85f);
            SetFade(fragments, Amber, Orange, .9f);
            SetSize(fragments, 1f, .85f, .2f);
            SetRotation(fragments);
            var rotation = fragments.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (prefab == null) throw new InvalidOperationException("Unity could not save the particle prefab.");
            AssetDatabase.SaveAssets();
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            Debug.Log("Weakpoint Impact: created " + path + ". Assign it to PlayerGun > Weakpoint Impact Particles.", prefab);
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static ParticleSystem Child(Transform parent, string name, Material mat, int count,
        float minLife, float maxLife, float minSpeed, float maxSpeed, float minSize, float maxSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        // PlayerGun spawns with Quaternion.LookRotation(hit.normal), so local +Z is outward.
        go.transform.localPosition = new Vector3(0f, 0f, .045f);
        return Setup(go, mat, count, minLife, maxLife, minSpeed, maxSpeed, minSize, maxSize, .12f);
    }

    private static ParticleSystem Setup(GameObject go, Material mat, int count, float minLife, float maxLife,
        float minSpeed, float maxSpeed, float minSize, float maxSize, float duration)
    {
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.duration = duration;
        main.playOnAwake = true;
        main.prewarm = false;
        main.startDelay = 0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = Color.white;
        main.startRotation = 0f;
        main.gravityModifier = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = count;
        main.stopAction = ParticleSystemStopAction.None;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape;
        shape.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = mat;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return ps;
    }

    private static void SetCone(ParticleSystem ps, float angle, float radius, float offset)
    {
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = angle;
        shape.radius = radius;
        shape.position = new Vector3(0f, 0f, offset);
    }
    private static void SetGravity(ParticleSystem ps, float value)
    {
        var main = ps.main;
        main.gravityModifier = value;
    }
    private static void SetRotation(ParticleSystem ps)
    {
        var main = ps.main;
        main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
    }
    private static void SetFade(ParticleSystem ps, Color first, Color last, float opacity)
    {
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(first, 0f), new GradientColorKey(Color.Lerp(first, last, .6f), .45f), new GradientColorKey(last, 1f) },
            new[] { new GradientAlphaKey(opacity, 0f), new GradientAlphaKey(opacity * .85f, .18f), new GradientAlphaKey(opacity * .32f, .65f), new GradientAlphaKey(0f, 1f) });
        var color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(g);
    }
    private static void SetSize(ParticleSystem ps, float start, float middle, float end)
    {
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, start), new Keyframe(.28f, middle), new Keyframe(1f, end)));
    }
    private static Material CreateMaterial(string folder, string name, Shader shader, Texture2D texture, float emission)
    {
        var material = new Material(shader) { name = name };
        material.SetTexture("_MainTex", texture);
        material.SetColor("_Tint", new Color(emission, emission, emission, 1f));
        AssetDatabase.CreateAsset(material, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".mat"));
        return material;
    }
    private static Texture2D CreateTexture(string folder, string name, int kind)
    {
        const int n = 64;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
        texture.name = name;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float u = (x + .5f) * 2f / n - 1f;
            float v = (y + .5f) * 2f / n - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float alpha;
            if (kind == 1)
            {
                float a = Mathf.Atan2(v, u);
                float irregular = .72f + .024f * Mathf.Sin(a * 9f) + .018f * Mathf.Cos(a * 17f);
                float d = (r - irregular) / .062f;
                alpha = Mathf.Exp(-d * d * 1.7f) * (.72f + .28f * Mathf.Cos(a * 5f));
                alpha *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.86f, 1f, r));
            }
            else if (kind == 2)
            {
                float diamond = Mathf.Abs(u) + Mathf.Abs(v) * .8f;
                alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.56f, .91f, diamond));
            }
            else
            {
                alpha = Mathf.Pow(Mathf.Max(0f, 1f - r * r), 3f) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.75f, 1f, r)));
            }
            pixels[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        AssetDatabase.CreateAsset(texture, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".asset"));
        return texture;
    }
}
#endif
