using UnityEngine;

[CreateAssetMenu(menuName = "Tarot/Card Definition", fileName = "TarotCard")]
public sealed class TarotCardDefinition : ScriptableObject
{
    [Tooltip("Stable, unique ID. Do not change once used by save data or analytics.")]
    public string cardId;
    public string displayName;
    public string numeral;
    [Tooltip("Display label only. The effect implementation owns its actual duration.")]
    public string consequenceType = "CURSE";
    [TextArea(3, 8)] public string description;
    [Min(0f)] public float drawWeight = 1f;
    public bool enabledForDraw = true;
    [Header("3D preview (render-only asset)")]
    [Tooltip("Assign the finished card prefab, including front, back and edge materials.")]
    public GameObject previewPrefab;
    [Tooltip("Optional orientation correction. Leave zero for card prefabs whose front faces +Z. Use Y=180 for a prefab whose front faces -Z.")]
    public Vector3 previewEuler;
    // Keep legacy data serialized to avoid destructive asset migration. No longer used.
    [HideInInspector] public Material frontMaterial;
    [HideInInspector] public string frontRendererPath;
    [HideInInspector] public int frontMaterialSlot;
    [Header("Gameplay")]
    public TarotEffect effect;
    [Tooltip("Front-face 2D art for the in-run HUD. Import as Sprite (2D and UI).") ]
    public Sprite hudSprite;
    public TarotCategory category = TarotCategory.Unspecified;
}
