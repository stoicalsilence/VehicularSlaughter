using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Inventory/Item Pool")]
public sealed class InventoryItemPool : ScriptableObject
{
    public List<ItemDefinition> items = new List<ItemDefinition>();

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
