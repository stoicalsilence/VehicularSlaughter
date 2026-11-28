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
    public GameObject previewPrefab;
    [Tooltip("Correction applied before fitting. At zero yaw the front faces the preview camera at negative Z.")]
    public Vector3 previewEuler;
    [Tooltip("Optional face material for a shared card mesh. The back material stays unchanged.")]
    public Material frontMaterial;
    [Tooltip("Relative path from prefab root to the MeshRenderer. Empty = first MeshRenderer.")]
    public string frontRendererPath;
    [Min(0)] public int frontMaterialSlot;
    [Header("Gameplay")]
    public TarotEffect effect;
}
