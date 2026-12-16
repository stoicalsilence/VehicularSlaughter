using TMPro;
using UnityEngine;

public sealed class LoadoutCanvas : MenuCanvas
{
    public SalvageMenuButton[] slots;
    public SalvageMenuButton previous, next, deploy, backKey;
    public TextMeshProUGUI itemName, notes, position;
    public EquipmentPreview display;
}
