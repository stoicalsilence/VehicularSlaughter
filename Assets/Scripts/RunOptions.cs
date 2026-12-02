using System;
using UnityEngine;

/// <summary>Player preferences shared by the pause UI and the systems they control.</summary>
public static class RunOptions
{
    private const string Prefix = "TacticalSalvage.";
    private static bool dirty;

    public static float MasterVolume { get; private set; }
    public static float MusicVolume { get; private set; }
    public static float LookSensitivity { get; private set; }
    public static bool InvertLook { get; private set; }
    public static bool DamageNumbers { get; private set; }
    public static bool Hitmarkers { get; private set; }
    public static float BloomStrength { get; private set; }
    public static bool AmbientOcclusion { get; private set; }
    public static event Action MusicChanged;
    public static event Action PostProcessingChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        dirty = false;
        MusicChanged = null;
        PostProcessingChanged = null;
        BloomStrength = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Bloom", 1f));
        AmbientOcclusion = PlayerPrefs.GetInt(Prefix + "AmbientOcclusion", 1) != 0;
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", 1f));
        MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Music", 1f));
        LookSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Look", 1f), .25f, 3f);
        InvertLook = PlayerPrefs.GetInt(Prefix + "InvertY", 0) != 0;
        DamageNumbers = PlayerPrefs.GetInt(Prefix + "DamageNumbers", 1) != 0;
        Hitmarkers = PlayerPrefs.GetInt(Prefix + "Hitmarkers", 1) != 0;
        AudioListener.volume = MasterVolume;
        string quality = PlayerPrefs.GetString(Prefix + "Quality", "");
        int index = Array.IndexOf(QualitySettings.names, quality);
        if (index >= 0 && index != QualitySettings.GetQualityLevel())
            QualitySettings.SetQualityLevel(index);
        ApplySavedVSync();
    }

    public static void SetMaster(float volume)
    {
        MasterVolume = Mathf.Clamp01(volume);
        AudioListener.volume = MasterVolume;
        PlayerPrefs.SetFloat(Prefix + "Master", MasterVolume);
        dirty = true;
    }

    public static void SetMusic(float volume)
    {
        MusicVolume = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(Prefix + "Music", MusicVolume);
        dirty = true;
        MusicChanged?.Invoke();
    }

    public static void SetSensitivity(float multiplier)
    {
        LookSensitivity = Mathf.Clamp(multiplier, .25f, 3f);
        PlayerPrefs.SetFloat(Prefix + "Look", LookSensitivity);
        dirty = true;
    }

    public static void SetInvert(bool on) { InvertLook = on; SetFlag("InvertY", on); }
    public static void SetNumbers(bool on) { DamageNumbers = on; SetFlag("DamageNumbers", on); }
    public static void SetHitmarkers(bool on) { Hitmarkers = on; SetFlag("Hitmarkers", on); }

    public static void SetBloomStrength(float fraction)
    {
        BloomStrength = Mathf.Clamp01(fraction);
        PlayerPrefs.SetFloat(Prefix + "Bloom", BloomStrength);
        dirty = true;
        PostProcessingChanged?.Invoke();
    }

    public static void SetAmbientOcclusion(bool on)
    {
        AmbientOcclusion = on;
        SetFlag("AmbientOcclusion", on);
        PostProcessingChanged?.Invoke();
    }

    public static void SetVSync(bool on)
    {
        QualitySettings.vSyncCount = on ? 1 : 0;
        SetFlag("VSync", on);
    }

    public static void SetQuality(int index)
    {
        string[] names = QualitySettings.names;
        if (index < 0 || index >= names.Length) return;
        QualitySettings.SetQualityLevel(index);
        PlayerPrefs.SetString(Prefix + "Quality", names[index]);
        ApplySavedVSync();
        dirty = true;
    }

    private static void ApplySavedVSync()
    {
        if (PlayerPrefs.HasKey(Prefix + "VSync"))
            QualitySettings.vSyncCount = PlayerPrefs.GetInt(Prefix + "VSync") != 0 ? 1 : 0;
    }

    private static void SetFlag(string key, bool on)
    {
        PlayerPrefs.SetInt(Prefix + key, on ? 1 : 0);
        dirty = true;
    }

    public static void Save()
    {
        if (!dirty) return;
        PlayerPrefs.Save();
        dirty = false;
    }
}
