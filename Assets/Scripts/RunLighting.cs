using System;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class RunLighting : MonoBehaviour
{
    public enum Look { BleakDay, ArizonaEvening }
    private enum Schedule { Alternate, BleakDayOnly, ArizonaEveningOnly }

    [Serializable]
    public sealed class Preset
    {
        public Material skybox;
        public Vector3 sunAngles;
        public Color sunlight = Color.white;
        [Min(0f)] public float intensity = 1f;
        [Range(0f, 1f)] public float shadowStrength = 1f;
        public Color sky, horizon, ground, fog;
        [Min(0f)] public float fogStart;
        [Min(1f)] public float fogEnd = 700f;
    }

    private const string LastLookKey = "VS.RunLighting.LastLook";
    [Tooltip("Alternate on each new run, or lock the arena to one look.")]
    [SerializeField] private Schedule schedule = Schedule.Alternate;
    [Tooltip("The first look when there is no previous run. Subsequent runs alternate across restarts.")]
    [SerializeField] private Look firstLook = Look.BleakDay;
    [SerializeField] private Light sun;
    [SerializeField] private Preset bleakDay;
    [SerializeField] private Preset arizonaEvening;

    public Light Sun => sun;

    public Material SkyboxFor(Look look) => (look == Look.BleakDay ? bleakDay : arizonaEvening)?.skybox;

    internal void OnRunStarted()
    {
        var desert = RunLoadout.Desert;
        if (desert != null)
        {
            const string desertKey = LastLookKey + ".Desert";
            bool evening = PlayerPrefs.GetInt(desertKey, -1) == 0 &&
                desert.sunset != null && desert.sunset.skybox != null;
            if (ApplyPreset(evening ? desert.sunset : desert.lighting))
            {
                PlayerPrefs.SetInt(desertKey, evening ? 1 : 0);
                PlayerPrefs.Save();
                return;
            }
        }
        Look look;
        if (schedule == Schedule.Alternate)
        {
            int lastLook = PlayerPrefs.GetInt(LastLookKey, -1);
            look = lastLook == (int)Look.BleakDay ? Look.ArizonaEvening :
                lastLook == (int)Look.ArizonaEvening ? Look.BleakDay : firstLook;
        }
        else
            look = schedule == Schedule.BleakDayOnly ? Look.BleakDay : Look.ArizonaEvening;

        if (ApplyLook(look))
        {
            PlayerPrefs.SetInt(LastLookKey, (int)look);
            PlayerPrefs.Save();
        }
    }

    // The Editor preview uses this path without advancing the run sequence.
    public bool ApplyLook(Look look)
        => ApplyPreset(look == Look.BleakDay ? bleakDay : arizonaEvening);

    public bool ApplyPreset(Preset preset)
    {
        if (sun == null || preset == null || preset.skybox == null)
        {
            Debug.LogWarning("Run lighting needs a directional light and a skybox for the selected look.", this);
            return false;
        }
        sun.transform.rotation = Quaternion.Euler(preset.sunAngles);
        sun.color = preset.sunlight;
        sun.intensity = preset.intensity;
        sun.shadowStrength = preset.shadowStrength;
        RenderSettings.sun = sun;
        RenderSettings.skybox = preset.skybox;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = preset.sky;
        RenderSettings.ambientEquatorColor = preset.horizon;
        RenderSettings.ambientGroundColor = preset.ground;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = preset.fog;
        RenderSettings.fogStartDistance = preset.fogStart;
        RenderSettings.fogEndDistance = Mathf.Max(preset.fogStart + 1f, preset.fogEnd);
        DynamicGI.UpdateEnvironment();
        return true;
    }
}
