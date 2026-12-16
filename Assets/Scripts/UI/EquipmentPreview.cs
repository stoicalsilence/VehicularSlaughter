using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class EquipmentPreview : MonoBehaviour
{
    public RectTransform window;
    [Tooltip("Total clearance around the preview artwork, in canvas units.")]
    public Vector2 padding = new Vector2(100, 28);
    public RawImage[] faces;
    public TextMeshProUGUI empty;
}
