using UnityEngine.Rendering.PostProcessing;

/// <summary>Applies player preferences to the gameplay volume's runtime settings.</summary>
internal sealed class GameplayPostProcessing
{
    private readonly PostProcessVolume volume;
    private readonly PostProcessProfile profile;
    private readonly bool ownsProfile;
    private readonly Bloom bloom;
    private readonly AmbientOcclusion occlusion;
    private readonly float authoredBloom;
    internal bool HasBloom => bloom != null;
    internal bool HasOcclusion => occlusion != null;

    internal GameplayPostProcessing(PostProcessVolume volume)
    {
        this.volume = volume;
        ownsProfile = !volume.HasInstantiatedProfile();
        profile = volume.profile;
        if (profile.TryGetSettings(out Bloom glow) && glow.active && glow.enabled.value &&
            glow.intensity.overrideState && glow.intensity.value > 0f)
        {
            bloom = glow;
            authoredBloom = glow.intensity.value;
        }
        if (profile.TryGetSettings(out AmbientOcclusion ao) && ao.active && ao.enabled.value)
            occlusion = ao;

        RunOptions.PostProcessingChanged += Apply;
        Apply();
    }

    private void Apply()
    {
        if (bloom != null) bloom.intensity.value = authoredBloom * RunOptions.BloomStrength;
        if (occlusion != null) occlusion.active = RunOptions.AmbientOcclusion;
    }

    internal void Dispose()
    {
        RunOptions.PostProcessingChanged -= Apply;
        if (bloom != null) bloom.intensity.value = authoredBloom;
        if (occlusion != null) occlusion.active = true;
        if (!ownsProfile || profile == null) return;
        if (volume != null && volume.HasInstantiatedProfile() && volume.profile == profile)
            volume.profile = null;
        RuntimeUtilities.DestroyProfile(profile, true);
    }
}
