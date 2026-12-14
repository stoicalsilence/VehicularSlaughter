using UnityEngine;

public enum LoadoutSlot { Weapon, Vehicle, Perk }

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

    internal bool IsConfigured => !string.IsNullOrWhiteSpace(saveId) &&
        !string.IsNullOrWhiteSpace(displayName) && (slot != LoadoutSlot.Weapon || weapon != null);
    internal string OwnershipKey => "VS.Loadout.Owned." + saveId;
    internal bool Owned => initiallyOwned || PlayerPrefs.GetInt(OwnershipKey) == 1;
}
