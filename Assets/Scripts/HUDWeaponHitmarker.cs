using UnityEngine;
using UnityEngine.UI;

/// <summary>One screen-space graphic, no textures, animations or per-enemy objects.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasRenderer))]
[AddComponentMenu("UI/HUD Weapon Hitmarker")]
public sealed class HUDWeaponHitmarker : MaskableGraphic
{
    [Header("Visibility")]
    [SerializeField] private bool showNormalHits = true;
    [SerializeField] private bool showWeakpointHits = true;
    [Header("Normal Hit")]
    [SerializeField] private Color normalColor = new Color(1f, 1f, 1f, .85f);
    [SerializeField, Min(.01f)] private float normalDuration = .12f;
    [SerializeField, Min(0f)] private float normalGap = 9f;
    [SerializeField, Min(1f)] private float normalArmLength = 6f;
    [SerializeField, Min(.5f)] private float normalThickness = 1.5f;
    [Header("Weakpoint Hit")]
    [SerializeField] private Color weakpointColor = new Color(1f, .75f, .25f, 1f);
    [SerializeField, Min(.01f)] private float weakpointDuration = .20f;
    [SerializeField, Min(0f)] private float weakpointGap = 11f;
    [SerializeField, Min(1f)] private float weakpointArmLength = 9f;
    [SerializeField, Min(.5f)] private float weakpointThickness = 2.5f;
    [SerializeField, Min(1f)] private float weakpointPunchScale = 1.35f;
    [SerializeField] private bool outerAccent = true;
    [Header("Readability")]
    [SerializeField] private Color outlineColor = new Color(0f, 0f, 0f, .75f);
    [SerializeField, Min(0f)] private float outlineThickness = 1f;

    private bool activePulse, weakpoint;
    private float elapsed;

    protected override void OnEnable()
    {
        base.OnEnable();
        raycastTarget = false;
        Clear();
    }

    protected override void OnDisable()
    {
        activePulse = false;
        base.OnDisable();
    }

    public void Pulse(bool isWeakpoint)
    {
        if (!RunOptions.Hitmarkers || !isActiveAndEnabled || Time.timeScale <= 0f) return;
        if (isWeakpoint ? !showWeakpointHits : !showNormalHits) return;
        // Body shots in a rapid burst must not erase a visible weakpoint marker.
        if (activePulse && weakpoint && !isWeakpoint) return;
        weakpoint = isWeakpoint;
        elapsed = 0f;
        activePulse = true;
        SetVerticesDirty();
    }

    public void Clear()
    {
        if (!activePulse) return;
        activePulse = false;
        SetVerticesDirty();
    }

    private void Update()
    {
        if (!activePulse) return;
        if (Time.timeScale <= 0f) { Clear(); return; }
        elapsed += Time.unscaledDeltaTime;
        if (elapsed >= Duration) Clear();
        else SetVerticesDirty();
    }

    private float Duration => Mathf.Max(.01f, weakpoint ? weakpointDuration : normalDuration);

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (!activePulse) return;
        float t = Mathf.Clamp01(elapsed / Duration);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, 1f, t));
        float punch = weakpoint ? Mathf.Lerp(Mathf.Max(1f, weakpointPunchScale), 1f,
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 3f))) : 1f;
        float gap = Mathf.Max(0f, weakpoint ? weakpointGap : normalGap) * punch;
        float length = Mathf.Max(1f, weakpoint ? weakpointArmLength : normalArmLength) * punch;
        float thickness = Mathf.Max(.5f, weakpoint ? weakpointThickness : normalThickness);
        Color ink = (weakpoint ? weakpointColor : normalColor) * color;
        ink.a *= fade;
        Color edge = outlineColor;
        edge.a *= fade * color.a;
        Vector2 center = rectTransform.rect.center;
        for (int i = 0; i < 4; i++)
        {
            Vector2 dir = new Vector2((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f) * .70710678f;
            Vector2 a = center + dir * gap;
            Vector2 b = center + dir * (gap + length);
            Stroke(vh, a, b, thickness, ink, edge);
            if (weakpoint && outerAccent)
            {
                Vector2 c = b + dir * (3f * punch);
                Vector2 d = c + dir * (3f * punch);
                Stroke(vh, c, d, thickness * .65f, ink, edge);
            }
        }
    }

    private void Stroke(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color ink, Color edge)
    {
        float border = Mathf.Max(0f, outlineThickness);
        if (border > 0f && edge.a > 0f)
        {
            Vector2 d = (b - a).normalized;
            Quad(vh, a - d * border, b + d * border, thickness + border * 2f, edge);
        }
        Quad(vh, a, b, thickness, ink);
    }

    private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
    {
        Vector2 d = (b - a).normalized;
        Vector2 n = new Vector2(-d.y, d.x) * (width * .5f);
        int start = vh.currentVertCount;
        Color32 c = color;
        vh.AddVert(a - n, c, Vector2.zero);
        vh.AddVert(a + n, c, Vector2.zero);
        vh.AddVert(b + n, c, Vector2.zero);
        vh.AddVert(b - n, c, Vector2.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start, start + 2, start + 3);
    }
}
