using UnityEngine;

internal static class GameUIResolution
{
    internal static readonly Vector2 Reference = new Vector2(1920f, 1080f);

    // IMGUI overlays use the same uniform fit as CanvasScaler.Expand.
    internal static Matrix4x4 OverlayMatrix
    {
        get
        {
            float scale = Mathf.Min(Screen.width / Reference.x, Screen.height / Reference.y);
            return GUI.matrix * Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        }
    }
}
