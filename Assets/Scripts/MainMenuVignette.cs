using UnityEngine;
using UnityEngine.UI;

// A transparent edge lets the sky meet the title without a rectangular panel over the car.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class MainMenuVignette : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        var r = GetPixelAdjustedRect();
        mesh.Clear();
        var dark = new Color32(10, 19, 24, 242);
        mesh.AddVert(new Vector2(r.xMin, r.yMin), dark, new Vector2(.5f, .5f));
        mesh.AddVert(new Vector2(r.xMin, r.yMax), dark, new Vector2(.5f, .5f));
        var feather = new Color32(10, 19, 24, 0);
        mesh.AddVert(new Vector2(r.xMax, r.yMax), feather, new Vector2(.5f, .5f));
        mesh.AddVert(new Vector2(r.xMax, r.yMin), feather, new Vector2(.5f, .5f));
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(0, 2, 3);
    }
}
