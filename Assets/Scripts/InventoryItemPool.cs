using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Inventory/Item Pool")]
public sealed class InventoryItemPool : ScriptableObject
{
    public List<ItemDefinition> items = new List<ItemDefinition>();

    internal const string BumperId = "85eb8c8aa1cf4405b286954112776acb";
    internal const string MaceId = "9172ccb18f034d8a8e7c7b9d23bb8a4c";

    private void OnEnable()
    {
        // Upgrade legacy item definitions when the shared pool loads.
        var mace = items?.Find(item => item?.unlockId == MaceId);
        if (mace != null && !mace.allowDuplicates && mace.maxStacks == 1)
        {
            mace.allowDuplicates = true;
            mace.maxStacks = 5;
        }
        UpdateDescription("3d99610df7e54cf0af35749da15e7341", "for 20 seconds.", "for 30 seconds.");
        UpdateDescription("e89b76804f374317b802983dad0026f1", "for 15 seconds.", "for 30 seconds.");
        UpdateDescription("3e48f3fdd9b943d19c1e780af0f88b39", "Transfer 20%", "Transfer 50%");
        var bumper = items?.Find(item => item?.unlockId == BumperId);
        if (bumper == null || bumper.description != "Increase Ram Damage") return;
        bumper.description = "Reduce damage taken from ramming enemies by 15%.";
        bumper.statModifiers?.Clear();
    }

    private void UpdateDescription(string id, string previous, string replacement)
    {
        var item = items?.Find(entry => entry?.unlockId == id);
        if (item != null) item.description = item.description?.Replace(previous, replacement);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Unity duplicates the final list entry when the Inspector adds a row.
        var ids = new HashSet<string>();
        foreach (var item in items)
        {
            if (item == null) continue;
            // TextMeshPro draws over the current line on a standalone carriage return.
            if (item.description != null && item.description.Contains("\r"))
                item.description = item.description.Replace("\r\n", "\n").Replace('\r', '\n');
            if (string.IsNullOrEmpty(item.unlockId) || !ids.Add(item.unlockId))
            {
                item.unlockId = System.Guid.NewGuid().ToString("N");
                ids.Add(item.unlockId);
            }
        }
    }
#endif
}
