using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Editor only. All generated prefabs are native ParticleSystems with saved material references.
public static class VehicleImpactPrefabBuilder
{
    private const string ShaderName = "Custom/VehicularSlaughter/VehicleImpactParticle";
    private static readonly Color WhiteHot = new Color(1f, .95f, .76f);
    private static readonly Color Gold = new Color(1f, .68f, .23f);
    private static readonly Color Orange = new Color(1f, .27f, .055f);
    private static readonly Color Red = new Color(.90f, .13f, .045f);
    private static readonly Color Steel = new Color(.55f, .59f, .58f);
    private static readonly Color DarkSteel = new Color(.24f, .27f, .26f);
    private static readonly Color Dust = new Color(.49f, .44f, .36f);
    private static readonly Color Ash = new Color(.27f, .28f, .27f);

    private sealed class Materials
    {
        public Material flash, sparks, embers, chips, smoke, ring;
    }

    [MenuItem("Tools/Combat FX/Create Vehicle Impact Prefabs")]
    private static void Create()
    {
        Shader shader = Shader.Find(ShaderName);
        if (shader == null || !shader.isSupported)
        {
            EditorUtility.DisplayDialog("Vehicle Impact FX", "Import VehicleImpactParticle.shader and resolve any shader errors first.", "OK");
            return;
        }
        string absolute = EditorUtility.OpenFolderPanel("Choose an existing folder inside Assets", Application.dataPath, "");
        if (string.IsNullOrEmpty(absolute)) return;
        string assetRoot = Path.GetFullPath(Application.dataPath).Replace('\\', '/').TrimEnd('/');
        absolute = Path.GetFullPath(absolute).Replace('\\', '/').TrimEnd('/');
        if (!absolute.Equals(assetRoot, StringComparison.OrdinalIgnoreCase) &&
            !absolute.StartsWith(assetRoot + "/", StringComparison.OrdinalIgnoreCase))
        {
            EditorUtility.DisplayDialog("Vehicle Impact FX", "Select a folder inside this project's Assets folder.", "OK");
            return;
        }
        string parent = "Assets" + absolute.Substring(assetRoot.Length);
        if (!AssetDatabase.IsValidFolder(parent))
        {
            EditorUtility.DisplayDialog("Vehicle Impact FX", "The selected folder is not imported by Unity. Refresh the Project and try again.", "OK");
            return;
        }
        string desired = AssetDatabase.GenerateUniqueAssetPath(parent + "/VehicleImpactFX");
        string guid = AssetDatabase.CreateFolder(parent, Path.GetFileName(desired));
        string folder = AssetDatabase.GUIDToAssetPath(guid);
        if (string.IsNullOrEmpty(folder)) throw new InvalidOperationException("Could not create output folder.");
        try
        {
            var m = BuildMaterials(folder, shader);
            GameObject medium = SaveCrash(folder, m, false);
            SaveCrash(folder, m, true);
            SaveDamage(folder, m);
            AssetDatabase.SaveAssets();
            Selection.activeObject = medium;
            EditorGUIUtility.PingObject(medium);
            Debug.Log("Vehicle Impact FX: created three prefabs in " + folder + ". See the package README for assignment instructions.", medium);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("Vehicle Impact FX", "Generation failed. Check the Console; partial assets may remain in " + folder, "OK");
        }
    }

    private static GameObject SaveCrash(string folder, Materials m, bool heavy)
    {
        string name = heavy ? "CarCrash_Heavy" : "CarCrash_Medium";
        GameObject root = new GameObject(name);
        try
        {
            // Root is a real debris layer, and its maximum lifetime is deliberately
            // longer than every child. CarController destroys the instance using
            // root.main.duration + root.main.startLifetime.constantMax.
            ParticleSystem fragments = Setup(root, m.chips, heavy ? 23 : 12,
                heavy ? .55f : .38f, heavy ? 1.65f : 1.15f,
                heavy ? 3f : 2f, heavy ? 10f : 6f,
                heavy ? .07f : .045f, heavy ? .18f : .11f, .16f, 0f, false);
            Cone(fragments, 72f, heavy ? .22f : .12f, .07f);
            Gravity(fragments, 1.15f);
            ColorLife(fragments, Steel, DarkSteel, .9f, false);
            Size(fragments, .9f, 1f, .6f);
            Spin(fragments, 10f);

            ParticleSystem flash = Child(root.transform, "01 - Contact flash", m.flash, 1,
                .085f, heavy ? .16f : .115f, 0f, 0f,
                heavy ? 1.35f : .70f, heavy ? 1.65f : .96f, .16f, 0f, false);
            flash.transform.localPosition = Vector3.forward * .09f;
            ColorLife(flash, WhiteHot, Orange, heavy ? .9f : .78f, false);
            Size(flash, .65f, 1f, .13f);

            ParticleSystem sparks = Child(root.transform, "02 - Ballistic metal sparks", m.sparks, heavy ? 50 : 26,
                heavy ? .19f : .13f, heavy ? .65f : .43f,
                heavy ? 6f : 4f, heavy ? 17f : 11f,
                heavy ? .035f : .026f, heavy ? .085f : .059f, .16f, 0f, false);
            Cone(sparks, heavy ? 72f : 58f, heavy ? .18f : .10f, .075f);
            Gravity(sparks, .92f);
            ColorLife(sparks, WhiteHot, Orange, .96f, false);
            Size(sparks, 1f, .85f, .05f);
            Stretch(sparks, heavy ? 2.4f : 2.0f, heavy ? .038f : .032f);

            ParticleSystem glow = Child(root.transform, "03 - Hot fragments", m.embers, heavy ? 15 : 8,
                .24f, heavy ? .92f : .60f, 2f, heavy ? 8f : 5f,
                .035f, heavy ? .11f : .075f, .16f, .025f, false);
            Cone(glow, 80f, heavy ? .25f : .14f, .075f);
            Gravity(glow, .75f);
            ColorLife(glow, Gold, Red, .9f, false);
            Size(glow, 1f, .85f, .08f);
            Spin(glow, 6f);

            ParticleSystem smoke = Child(root.transform, "04 - Impact dust", m.smoke, heavy ? 11 : 5,
                heavy ? .7f : .45f, heavy ? 1.40f : .95f,
                .6f, heavy ? 2.8f : 1.8f,
                heavy ? .68f : .40f, heavy ? 1.60f : .90f, .16f, .035f, false);
            Cone(smoke, 75f, heavy ? .24f : .15f, .10f);
            Gravity(smoke, -.06f);
            ColorLife(smoke, Dust, Ash, heavy ? .52f : .39f, true);
            Size(smoke, .43f, .86f, 1.35f);
            Spin(smoke, .65f);
            smoke.GetComponent<ParticleSystemRenderer>().sortingFudge = 0.25f;

            if (heavy)
            {
                ParticleSystem ring = Child(root.transform, "05 - Compression pulse", m.ring, 1,
                    .19f, .19f, 0f, 0f, 1.9f, 1.9f, .16f, 0f, false);
                ring.transform.localPosition = Vector3.forward * .12f;
                ColorLife(ring, WhiteHot, Gold, .58f, false);
                Size(ring, .16f, .72f, 1.25f);
                ring.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.Local;

                ParticleSystem secondary = Child(root.transform, "06 - Secondary spark spray", m.sparks, 14,
                    .14f, .38f, 3f, 8f, .026f, .055f, .16f, .075f, false);
                Cone(secondary, 82f, .20f, .07f);
                Gravity(secondary, .8f);
                ColorLife(secondary, Gold, Red, .8f, false);
                Size(secondary, 1f, .7f, .06f);
                Stretch(secondary, 1.7f, .035f);
            }
            return Save(root, folder + "/" + name + ".prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static GameObject SaveDamage(string folder, Materials m)
    {
        const string name = "CarTakeDamage";
        GameObject root = new GameObject(name);
        try
        {
            // Persistent child of the car, not a disposable crash prefab.
            // PlayOnAwake OFF, StopAction NONE, world-space particles and capacity
            // headroom allow the existing Stop()/Play() damage calls to replay it.
            ParticleSystem sparks = Setup(root, m.sparks, 16, .12f, .32f,
                2.5f, 7f, .028f, .065f, .14f, 0f, true);
            Hull(sparks);
            Gravity(sparks, .85f);
            ColorLife(sparks, WhiteHot, Red, .95f, false);
            Size(sparks, 1f, .7f, .06f);
            Stretch(sparks, 1.8f, .033f);

            ParticleSystem flash = Child(root.transform, "01 - Red-orange hull glints", m.flash, 3,
                .075f, .14f, 0f, 0f, .24f, .46f, .14f, 0f, true);
            Hull(flash);
            ColorLife(flash, Gold, Red, .7f, false);
            Size(flash, .72f, 1f, .1f);

            ParticleSystem embers = Child(root.transform, "02 - Hot metal flecks", m.embers, 7,
                .18f, .46f, 1f, 3.8f, .035f, .075f, .14f, 0f, true);
            Hull(embers);
            Gravity(embers, .62f);
            ColorLife(embers, Orange, Red, .88f, false);
            Size(embers, 1f, .7f, .1f);
            Spin(embers, 8f);

            ParticleSystem smoke = Child(root.transform, "03 - Small damage puffs", m.smoke, 3,
                .30f, .58f, .18f, .7f, .25f, .49f, .14f, 0f, true);
            Hull(smoke);
            Gravity(smoke, -.08f);
            ColorLife(smoke, Ash, DarkSteel, .32f, true);
            Size(smoke, .55f, .9f, 1.15f);
            Spin(smoke, .6f);
            return Save(root, folder + "/" + name + ".prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static GameObject Save(GameObject root, string path)
    {
        GameObject asset = PrefabUtility.SaveAsPrefabAsset(root, path);
        if (asset == null) throw new InvalidOperationException("Failed to save " + path);
        return asset;
    }

    private static ParticleSystem Child(Transform parent, string name, Material mat, int count,
        float minLife, float maxLife, float minSpeed, float maxSpeed, float minSize, float maxSize,
        float duration, float burstTime, bool reusable)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return Setup(go, mat, count, minLife, maxLife, minSpeed, maxSpeed, minSize, maxSize, duration, burstTime, reusable);
    }

    private static ParticleSystem Setup(GameObject go, Material mat, int count,
        float minLife, float maxLife, float minSpeed, float maxSpeed, float minSize, float maxSize,
        float duration, float burstTime, bool reusable)
    {
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.prewarm = false;
        main.playOnAwake = false;
        main.duration = duration;
        main.startDelay = 0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = Color.white;
        main.startRotation = 0f;
        main.gravityModifier = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.stopAction = ParticleSystemStopAction.None;
        main.maxParticles = reusable ? count * 5 : count;
        main.useUnscaledTime = false;
        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(burstTime, (short)count) });
        var shape = ps.shape;
        shape.enabled = false;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = mat;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
        });
        return ps;
    }

    private static void Cone(ParticleSystem ps, float angle, float radius, float offset)
    {
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = angle;
        shape.radius = radius;
        shape.radiusThickness = 1f;
        shape.position = Vector3.forward * offset;
    }

    private static void Hull(ParticleSystem ps)
    {
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 1f;
        shape.radiusThickness = .15f;
        shape.scale = new Vector3(1.05f, .48f, 1.65f);
        shape.position = new Vector3(0f, .10f, 0f);
    }

    private static void Gravity(ParticleSystem ps, float value)
    {
        var main = ps.main;
        main.gravityModifier = value;
    }

    private static void Spin(ParticleSystem ps, float speed)
    {
        var main = ps.main;
        main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
        var rotation = ps.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-speed, speed);
    }

    private static void Stretch(ParticleSystem ps, float length, float velocity)
    {
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = length;
        renderer.velocityScale = velocity;
        renderer.cameraVelocityScale = 0f;
    }

    private static void ColorLife(ParticleSystem ps, Color first, Color last, float alpha, bool softIn)
    {
        Gradient g = new Gradient();
        g.SetKeys(new[] {
            new GradientColorKey(first, 0f),
            new GradientColorKey(Color.Lerp(first, last, .4f), .38f),
            new GradientColorKey(last, 1f)
        }, new[] {
            new GradientAlphaKey(softIn ? alpha * .12f : alpha, 0f),
            new GradientAlphaKey(alpha, .13f),
            new GradientAlphaKey(alpha * .56f, .48f),
            new GradientAlphaKey(0f, 1f)
        });
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(g);
    }

    private static void Size(ParticleSystem ps, float start, float mid, float end)
    {
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, start), new Keyframe(.28f, mid), new Keyframe(1f, end)));
    }

    private static Materials BuildMaterials(string folder, Shader shader)
    {
        Texture2D flash = Texture(folder, "Impact_SoftFlash", 0);
        Texture2D spark = Texture(folder, "Impact_Spark", 1);
        Texture2D chip = Texture(folder, "Impact_Chip", 2);
        Texture2D smoke = Texture(folder, "Impact_Smoke", 3);
        Texture2D ring = Texture(folder, "Impact_Ring", 4);
        return new Materials {
            flash = Material(folder, "FX_ImpactFlash", shader, flash, 2.8f, true),
            sparks = Material(folder, "FX_MetalSparks", shader, spark, 2.2f, true),
            embers = Material(folder, "FX_HotFragments", shader, chip, 1.65f, true),
            chips = Material(folder, "FX_MetalDebris", shader, chip, 1f, false),
            smoke = Material(folder, "FX_ImpactDust", shader, smoke, 1f, false),
            ring = Material(folder, "FX_ImpactRing", shader, ring, 1.8f, true)
        };
    }

    private static Material Material(string folder, string name, Shader shader, Texture2D tex, float intensity, bool additive)
    {
        Material mat = new Material(shader) { name = name };
        mat.SetTexture("_MainTex", tex);
        mat.SetColor("_Tint", new Color(intensity, intensity, intensity, 1f));
        mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        mat.SetFloat("_Additive", additive ? 1f : 0f);
        AssetDatabase.CreateAsset(mat, folder + "/" + name + ".mat");
        return mat;
    }

    private static Texture2D Texture(string folder, string name, int kind)
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false) {
            name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float u = (x + .5f) / n * 2f - 1f;
            float v = (y + .5f) / n * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float a = 0f, rgb = 1f;
            if (kind == 0)
            {
                a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.15f);
                a = Mathf.Clamp01(a * 1.55f + .16f * Mathf.Exp(-r * r * 22f));
            }
            else if (kind == 1)
            {
                // Dense center with tapered ends, suitable for stretched billboards.
                a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 1.25f) *
                    Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v)), .60f);
            }
            else if (kind == 2)
            {
                // Irregular angular silhouette, no imported mesh required.
                float d = Mathf.Max(Mathf.Abs(u + v * .22f) / .70f, Mathf.Abs(v - u * .34f) / .65f);
                d = Mathf.Max(d, (u + v) / .88f);
                d = Mathf.Max(d, (-u - v) / 1.02f);
                a = Mathf.Clamp01((1f - d) * 11f);
                rgb = Mathf.Clamp01(.68f + .26f * Mathf.PerlinNoise(u * 3f + 6f, v * 3f + 12f) + .16f * v);
            }
            else if (kind == 3)
            {
                float noise = .60f * Mathf.PerlinNoise(u * 2.7f + 13.2f, v * 2.7f + 8.3f) +
                    .28f * Mathf.PerlinNoise(u * 6.2f + 5.2f, v * 6.2f + 19.1f) +
                    .12f * Mathf.PerlinNoise(u * 12f + 28f, v * 12f + 2.4f);
                float edge = Mathf.Clamp01((1f - r) * 2.3f);
                a = Mathf.Clamp01((noise - .16f) * 1.45f) * edge * edge;
                rgb = .70f + .30f * noise;
            }
            else
            {
                float angle = Mathf.Atan2(v, u);
                float rr = r + .012f * Mathf.Sin(angle * 17f);
                float ring = Mathf.Exp(-Mathf.Pow((rr - .72f) / .055f, 2f));
                a = ring * (.72f + .28f * Mathf.Sin(angle * 9f + 1f) * Mathf.Sin(angle * 9f + 1f));
            }
            // Keep every texture's border transparent, avoiding stretched edge artifacts.
            a *= Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 12f);
            byte shade = (byte)Mathf.RoundToInt(Mathf.Clamp01(rgb) * 255f);
            pixels[y * n + x] = new Color32(shade, shade, shade, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        AssetDatabase.CreateAsset(tex, folder + "/" + name + ".asset");
        return tex;
    }
}
