using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Stages desktop window changes and keeps a last-known-good mode for the next launch.</summary>
internal sealed class DesktopDisplaySettings
{
    private const string WidthKey = "TacticalSalvage.ScreenWidth";
    private const string HeightKey = "TacticalSalvage.ScreenHeight";
    private const string ModeKey = "TacticalSalvage.FullScreenMode";
    private const float PreviewSeconds = 15f;

    internal static bool Available => Application.platform == RuntimePlatform.WindowsPlayer ||
        Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.LinuxPlayer;

    private readonly List<Vector2Int> sizes = new List<Vector2Int>();
    private FullScreenMode previousMode;
    private Vector2Int previousSize;
    private int index;
    private float deadline;
    internal bool Previewing { get; private set; }
    internal int SecondsLeft => Mathf.Max(0, Mathf.CeilToInt(deadline - Time.realtimeSinceStartup));
    internal FullScreenMode Mode { get; private set; }
    internal Vector2Int Size => sizes[index];
    internal int SizeCount => sizes.Count;

    internal DesktopDisplaySettings()
    {
        foreach (Resolution supported in Screen.resolutions)
            AddSize(new Vector2Int(supported.width, supported.height));

        // Some desktops report just the native mode. Smaller windows are still useful there.
        var desktop = Screen.currentResolution;
        foreach (var size in new[] { new Vector2Int(800, 600), new Vector2Int(1024, 768),
            new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440) })
            if (size.x <= desktop.width && size.y <= desktop.height) AddSize(size);

        AddSize(new Vector2Int(desktop.width, desktop.height));
        var current = new Vector2Int(Screen.width, Screen.height);
        AddSize(current);
        sizes.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        index = sizes.IndexOf(current);
        Mode = Screen.fullScreenMode;
    }

    private void AddSize(Vector2Int size)
    {
        if (size.x > 0 && size.y > 0 && !sizes.Contains(size)) sizes.Add(size);
    }

    internal void ToggleMode()
    {
        Mode = Mode == FullScreenMode.Windowed ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
    }

    internal void StepSize(int step) => index = (index + step + sizes.Count) % sizes.Count;

    internal bool TryPreview()
    {
        previousSize = new Vector2Int(Screen.width, Screen.height);
        previousMode = Screen.fullScreenMode;
        if (previousSize == Size && previousMode == Mode) return false;

        // A crash or forced exit during a preview must reopen the previous configuration.
        Save(previousSize, previousMode);
        deadline = Time.realtimeSinceStartup + PreviewSeconds;
        Previewing = true;
        Screen.SetResolution(Size.x, Size.y, Mode);
        return true;
    }

    internal void Keep()
    {
        if (!Previewing) return;
        // SetResolution takes effect at the end of the frame. The OS may adjust the requested size.
        Save(new Vector2Int(Screen.width, Screen.height), Screen.fullScreenMode);
        Previewing = false;
    }

    internal void Revert()
    {
        if (!Previewing) return;
        Previewing = false;
        Screen.SetResolution(previousSize.x, previousSize.y, previousMode);
    }

    private static void Save(Vector2Int size, FullScreenMode mode)
    {
        PlayerPrefs.SetInt(WidthKey, size.x);
        PlayerPrefs.SetInt(HeightKey, size.y);
        PlayerPrefs.SetInt(ModeKey, (int)mode);
        PlayerPrefs.Save();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Restore()
    {
        if (!Available || !PlayerPrefs.HasKey(ModeKey)) return;
        // Honor Unity's explicit launch overrides, including recovery launches.
        foreach (var arg in Environment.GetCommandLineArgs())
            if (arg == "-screen-width" || arg == "-screen-height" || arg == "-screen-fullscreen" ||
                arg == "-window-mode" || arg == "-popupwindow") return;

        int width = PlayerPrefs.GetInt(WidthKey);
        int height = PlayerPrefs.GetInt(HeightKey);
        var mode = (FullScreenMode)PlayerPrefs.GetInt(ModeKey);
        if (width <= 0 || height <= 0 || !Enum.IsDefined(typeof(FullScreenMode), mode)) return;
        // A different monitor may be attached on the next launch.
        var desktop = Screen.currentResolution;
        if (desktop.width > 0 && desktop.height > 0 && (width > desktop.width || height > desktop.height))
        {
            // A monitor can also advertise modes larger than its current desktop.
            bool supported = Array.Exists(Screen.resolutions, r => r.width == width && r.height == height);
            if (!supported)
            {
                width = desktop.width;
                height = desktop.height;
            }
        }
        if (width != Screen.width || height != Screen.height || mode != Screen.fullScreenMode)
            Screen.SetResolution(width, height, mode);
    }
}
