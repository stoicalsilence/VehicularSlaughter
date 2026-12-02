using UnityEngine;
using UnityEngine.UI;

/// <summary>Soft impact tint concentrated at the periphery, with a clear view of the fall.</summary>
public sealed class DeathVignette : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect r = rectTransform.rect;
        const int steps = 48;
        Vector2 half = r.size * .5f;
        for (int i = 0; i < steps; i++)
        {
            float angle = 2f * Mathf.PI * i / steps;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var edge = direction / Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y));
            mesh.AddVert(r.center + Vector2.Scale(half, direction * .42f), Color.clear, Vector2.zero);
            Color outer = color;
            outer.a *= .38f;
            mesh.AddVert(r.center + Vector2.Scale(half, edge * .84f), outer, Vector2.zero);
            mesh.AddVert(r.center + Vector2.Scale(half, edge), color, Vector2.zero);
        }
        for (int i = 0; i < steps; i++)
        {
            int a = i * 3, b = (i + 1) % steps * 3;
            for (int band = 0; band < 2; band++)
            {
                mesh.AddTriangle(a + band, b + band + 1, b + band);
                mesh.AddTriangle(a + band, a + band + 1, b + band + 1);
            }
        }
    }
}
