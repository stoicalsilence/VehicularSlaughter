using UnityEngine;
using UnityEngine.UI;

/// <summary>Configurable world-space bar for stationary hostile structures.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(DestructibleEnemyStructure))]
[DefaultExecutionOrder(110)]
public sealed class StructureHealthBar : MonoBehaviour
{
    [Header("Visibility")]
    [SerializeField] private bool showOnlyWhenDamaged;
    [SerializeField, Min(0f)] private float fullHealthVisibleDistance = 40f;
    [SerializeField, Min(0.1f)] private float maximumDistance = 90f;
    [SerializeField, Range(0f, .9f)] private float distanceFadeFraction = .25f;

    [Header("Size and Position (World Units)")]
    [SerializeField, Min(.01f)] private float width = 3.92f;
    [SerializeField, Min(.01f)] private float height = .182f;
    [SerializeField, Min(0f)] private float paddingAboveCollider = .35f;
    [Tooltip("Optional override for the automatic highest-collider position. Place above the structure. Padding is not applied to this anchor.")]
    [SerializeField] private Transform healthBarAnchor;
    [SerializeField] private Vector3 worldOffset;
    [SerializeField] private PlayerVehicleInteractor viewSource;

    [Header("Appearance")]
    [SerializeField] private Color healthColor = new Color(1f, .77f, .28f);
    [SerializeField] private Color trailColor = new Color(.95f, .44f, .15f);
    [SerializeField] private Color trackColor = new Color(.08f, .085f, .07f, .96f);
    [SerializeField] private Color borderColor = new Color(.86f, .72f, .43f);
    [SerializeField, Range(0f, .3f)] private float borderFraction = .077f;
    [SerializeField, Range(0f, .2f)] private float innerPaddingFraction = .077f;

    [Header("Animation")]
    [SerializeField] private bool showDamageTrail = true;
    [SerializeField, Min(0f)] private float fillSpeed = 4f;
    [SerializeField, Min(0f)] private float trailDelay = .25f;
    [SerializeField, Min(.01f)] private float trailDrainPerSecond = .7f;

    private DestructibleEnemyStructure owner;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform root, track, interior, fill, chip;
    private Image borderImage, trackImage, fillImage, chipImage;
    private float displayed, trail, lastHealth, damageUntil;
    private const float UnitsPerMetre = 100f;

    // Called by DestructibleEnemyStructure after its threat-scaled HP is initialized.
    public void Initialize(DestructibleEnemyStructure structure)
    {
        if (structure == null) return;
        owner = structure;
        if (viewSource == null) viewSource = FindObjectOfType<PlayerVehicleInteractor>();
        if (root == null)
        {
            var obj = new GameObject("Structure Health (runtime)", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            root = obj.GetComponent<RectTransform>();
            // Keep under the structure for lifecycle ownership. Scale compensated below.
            root.SetParent(transform, false);
            canvas = obj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            group = obj.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            borderImage = MakeImage("Border", root);
            trackImage = MakeImage("Track", root);
            track = trackImage.rectTransform;
            var innerObject = new GameObject("Interior", typeof(RectTransform));
            interior = innerObject.GetComponent<RectTransform>();
            interior.SetParent(track, false);
            chipImage = MakeImage("Recent damage", interior);
            chip = chipImage.rectTransform;
            fillImage = MakeImage("Health", interior);
            fill = fillImage.rectTransform;
        }
        displayed = trail = Fraction();
        lastHealth = owner.CurrentHealth;
        damageUntil = 0f;
        ApplyAppearance();
        SetFill(fill, displayed);
        SetFill(chip, trail);
        canvas.enabled = false;
    }

    private static Image MakeImage(string label, RectTransform parent)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Stretch(rect, 0f);
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    private static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * inset;
        rect.offsetMax = -Vector2.one * inset;
    }

    private void ApplyAppearance()
    {
        float w = Mathf.Max(.01f, width) * UnitsPerMetre;
        float h = Mathf.Max(.01f, height) * UnitsPerMetre;
        root.sizeDelta = new Vector2(w, h);
        float shortSide = Mathf.Min(w, h);
        float border = shortSide * Mathf.Clamp(borderFraction, 0f, .3f);
        float pad = Mathf.Min(shortSide * Mathf.Clamp(innerPaddingFraction, 0f, .2f), Mathf.Max(0f, shortSide * .49f - border));
        Stretch(track, border);
        Stretch(interior, pad);
        borderImage.color = borderColor;
        trackImage.color = trackColor;
        fillImage.color = healthColor;
        chipImage.color = trailColor;
        chipImage.enabled = showDamageTrail;
    }

    private static void SetFill(RectTransform bar, float value)
    {
        bar.anchorMin = Vector2.zero;
        bar.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        bar.offsetMin = Vector2.zero;
        bar.offsetMax = Vector2.zero;
    }

    private float Fraction() => Mathf.Clamp01(owner.CurrentHealth / Mathf.Max(1f, owner.MaxHealth));

    private void LateUpdate()
    {
        if (canvas == null) return;
        if (owner == null || !owner.IsTargetable) { canvas.enabled = false; return; }
        // Update the chip even while hidden so returning into range does not replay stale damage.
        float fraction = Fraction();
        if (owner.CurrentHealth < lastHealth) damageUntil = Time.time + Mathf.Max(0f, trailDelay);
        lastHealth = owner.CurrentHealth;
        displayed = fillSpeed <= 0f ? fraction : Mathf.MoveTowards(displayed, fraction, fillSpeed * Time.deltaTime);
        if (!showDamageTrail) trail = displayed;
        else if (Time.time >= damageUntil) trail = Mathf.MoveTowards(trail, fraction, Mathf.Max(.01f, trailDrainPerSecond) * Time.deltaTime);
        trail = Mathf.Max(trail, displayed);

        Camera cam = viewSource != null ? viewSource.ActiveViewCamera : null;
        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
        if (cam == null || !cam.isActiveAndEnabled) { canvas.enabled = false; return; }
        Vector3 position = (healthBarAnchor != null ? healthBarAnchor.position : owner.GetHealthBarPosition(paddingAboveCollider)) + worldOffset;
        float limit = Mathf.Max(.1f, maximumDistance);
        float distance = Vector3.Distance(position, cam.transform.position);
        bool wounded = owner.CurrentHealth < owner.MaxHealth;
        bool show = distance < limit && (wounded || (!showOnlyWhenDamaged && distance < fullHealthVisibleDistance));
        canvas.enabled = show;
        if (!show) return;
        float fade = limit * Mathf.Clamp(distanceFadeFraction, 0f, .9f);
        group.alpha = fade > 0f ? Mathf.Clamp01((limit - distance) / fade) : 1f;
        root.SetPositionAndRotation(position, cam.transform.rotation);
        // Compute scale along the billboard's local axes after rotation, compensating
        // for the parent's scale. A uniformly scaled root is recommended for no shear.
        Matrix4x4 parentMatrix = transform.localToWorldMatrix;
        Quaternion localRotation = root.localRotation;
        Vector3 axisX = parentMatrix.MultiplyVector(localRotation * Vector3.right);
        Vector3 axisY = parentMatrix.MultiplyVector(localRotation * Vector3.up);
        Vector3 axisZ = parentMatrix.MultiplyVector(localRotation * Vector3.forward);
        root.localScale = new Vector3(
            .01f / Mathf.Max(.0001f, axisX.magnitude),
            .01f / Mathf.Max(.0001f, axisY.magnitude),
            .01f / Mathf.Max(.0001f, axisZ.magnitude));
        ApplyAppearance();
        SetFill(fill, displayed);
        SetFill(chip, trail);
    }

    private void OnDisable()
    {
        if (canvas != null) canvas.enabled = false;
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }
}
