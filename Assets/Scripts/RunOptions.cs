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
    public static float PadHorizontal { get; private set; }
    public static float PadVertical { get; private set; }
    public static float MoveDeadZone { get; private set; }
    public static float LookDeadZone { get; private set; }
    public static bool PadInvertY { get; private set; }
    public static bool SwapSticks { get; private set; }
    public static bool InvertLook { get; private set; }
    public static bool DamageNumbers { get; private set; }
    public static bool Hitmarkers { get; private set; }
    public static float BloomStrength { get; private set; }
    public static bool AmbientOcclusion { get; private set; }
    public static float FootFieldOfView { get; private set; } = 80f;
    public static float VehicleFieldOfView { get; private set; } = 60f;
    public static bool ReducedMotion { get; private set; }
    public static bool ToggleRadioCharge { get; private set; }
    public static int FrameRateLimit { get; private set; }
    public static event Action CameraChanged;
    public static event Action MusicChanged;
    public static event Action PostProcessingChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        dirty = false;
        MusicChanged = null;
        PostProcessingChanged = null;
        CameraChanged = null;
        FootFieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "FootFOV", 80f), 60f, 110f);
        VehicleFieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "VehicleFOV", 60f), 50f, 100f);
        ReducedMotion = PlayerPrefs.GetInt(Prefix + "ReducedMotion", 0) != 0;
        ToggleRadioCharge = PlayerPrefs.GetInt(Prefix + "ToggleRadioCharge", 0) != 0;
        FrameRateLimit = SanitizeFrameLimit(PlayerPrefs.GetInt(Prefix + "FrameLimit", 0));
        BloomStrength = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Bloom", 1f));
        AmbientOcclusion = PlayerPrefs.GetInt(Prefix + "AmbientOcclusion", 1) != 0;
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", 1f));
        MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Music", 1f));
        LookSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Look", 1f), .25f, 3f);
        InvertLook = PlayerPrefs.GetInt(Prefix + "InvertY", 0) != 0;
        PadHorizontal = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "PadX", LookSensitivity), .25f, 3f);
        PadVertical = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "PadY", LookSensitivity), .25f, 3f);
        MoveDeadZone = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "MoveDead", .19f), 0f, .5f);
        LookDeadZone = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "LookDead", .16f), 0f, .5f);
        PadInvertY = PlayerPrefs.GetInt(Prefix + "PadInvertY", InvertLook ? 1 : 0) != 0;
        // Snapshot legacy shared preferences once, before the mouse can be tuned separately.
        if (!PlayerPrefs.HasKey(Prefix + "PadX")) SetPadHorizontal(PadHorizontal);
        if (!PlayerPrefs.HasKey(Prefix + "PadY")) SetPadVertical(PadVertical);
        if (!PlayerPrefs.HasKey(Prefix + "PadInvertY")) SetPadInvert(PadInvertY);
        SwapSticks = PlayerPrefs.GetInt(Prefix + "SwapSticks", 0) != 0;
        DamageNumbers = PlayerPrefs.GetInt(Prefix + "DamageNumbers", 1) != 0;
        Hitmarkers = PlayerPrefs.GetInt(Prefix + "Hitmarkers", 1) != 0;
        AudioListener.volume = MasterVolume;
        string quality = PlayerPrefs.GetString(Prefix + "Quality", "");
        int index = Array.IndexOf(QualitySettings.names, quality);
        if (index >= 0 && index != QualitySettings.GetQualityLevel())
            QualitySettings.SetQualityLevel(index);
        ApplySavedVSync();
        ApplyFrameLimit();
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

    private static float SetPadValue(string key, float value, float min, float max)
    {
        value = Mathf.Clamp(value, min, max);
        PlayerPrefs.SetFloat(Prefix + key, value);
        dirty = true;
        return value;
    }

    public static void SetPadHorizontal(float v) => PadHorizontal = SetPadValue("PadX", v, .25f, 3f);
    public static void SetPadVertical(float v) => PadVertical = SetPadValue("PadY", v, .25f, 3f);
    public static void SetMoveDeadZone(float v) => MoveDeadZone = SetPadValue("MoveDead", v, 0f, .5f);
    public static void SetLookDeadZone(float v) => LookDeadZone = SetPadValue("LookDead", v, 0f, .5f);
    public static void SetPadInvert(bool on) { PadInvertY = on; SetFlag("PadInvertY", on); }
    public static void SetSwapSticks(bool on)
    {
        SwapSticks = on;
        SetFlag("SwapSticks", on);
        GameInput.RefreshPrompts();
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
        if (on)
        {
            FrameRateLimit = 0;
            PlayerPrefs.SetInt(Prefix + "FrameLimit", 0);
        }
        ApplyFrameLimit();
        SetFlag("VSync", on);
    }

    public static void SetQuality(int index)
    {
        string[] names = QualitySettings.names;
        if (index < 0 || index >= names.Length) return;
        QualitySettings.SetQualityLevel(index);
        PlayerPrefs.SetString(Prefix + "Quality", names[index]);
        ApplySavedVSync();
        ApplyFrameLimit();
        dirty = true;
    }

    private static void ApplySavedVSync()
    {
        if (PlayerPrefs.HasKey(Prefix + "VSync"))
            QualitySettings.vSyncCount = PlayerPrefs.GetInt(Prefix + "VSync") != 0 ? 1 : 0;
    }

    public static void SetFootFieldOfView(float degrees)
    {
        FootFieldOfView = Mathf.Clamp(degrees, 60f, 110f);
        PlayerPrefs.SetFloat(Prefix + "FootFOV", FootFieldOfView);
        dirty = true;
        CameraChanged?.Invoke();
    }

    public static void SetVehicleFieldOfView(float degrees)
    {
        VehicleFieldOfView = Mathf.Clamp(degrees, 50f, 100f);
        PlayerPrefs.SetFloat(Prefix + "VehicleFOV", VehicleFieldOfView);
        dirty = true;
        CameraChanged?.Invoke();
    }

    public static void SetReducedMotion(bool on)
    {
        ReducedMotion = on;
        SetFlag("ReducedMotion", on);
        CameraChanged?.Invoke();
    }
    public static void SetToggleRadioCharge(bool on) { ToggleRadioCharge = on; SetFlag("ToggleRadioCharge", on); }

    public static void SetFrameRateLimit(int fps)
    {
        FrameRateLimit = SanitizeFrameLimit(fps);
        PlayerPrefs.SetInt(Prefix + "FrameLimit", FrameRateLimit);
        if (FrameRateLimit > 0) SetVSync(false);
        ApplyFrameLimit();
        dirty = true;
    }
    private static int SanitizeFrameLimit(int fps) => fps <= 0 ? 0 : Mathf.Clamp(fps, 30, 360);
    private static void ApplyFrameLimit()
    {
        if (FrameRateLimit > 0) QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = FrameRateLimit > 0 ? FrameRateLimit : -1;
    }

    private static void SetFlag(string key, bool on)
    {
        PlayerPrefs.SetInt(Prefix + key, on ? 1 : 0);
        dirty = true;
    }

    public static void Save()
    {
        GameInput.Save();
        if (!dirty) return;
        PlayerPrefs.Save();
        dirty = false;
    }
}
