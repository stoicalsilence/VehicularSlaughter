using UnityEngine;

public enum LoadoutSlot { Weapon, Vehicle, Map }

[CreateAssetMenu(menuName = "Loadout/Item")]
public sealed class LoadoutItem : ScriptableObject
{
    [Tooltip("Unique save identifier. Keep this stable when renaming released items.")]
    public string saveId;
    public LoadoutSlot slot;
    public string displayName;
    public Texture2D artwork;
    [TextArea(2, 8), Tooltip("One bullet per line.")]
    public string notes;
    public bool initiallyOwned;
    [Tooltip("For weapons, assign the profile registered on the run player's viewmodel.")]
    public PlayerGunProfile weapon;

    [Tooltip("Map slot only. Leave empty for the default Forest terrain.")]
    public DesertSettings desert;

    internal bool IsConfigured => !string.IsNullOrWhiteSpace(saveId) &&
        !string.IsNullOrWhiteSpace(displayName) && (slot != LoadoutSlot.Weapon || weapon != null);
    internal string OwnershipKey => "VS.Loadout.Owned." + saveId;
    internal bool Owned => slot == LoadoutSlot.Map
        ? desert == null || RunLoadout.DesertUnlocked
        : initiallyOwned || PlayerPrefs.GetInt(OwnershipKey) == 1;
}
