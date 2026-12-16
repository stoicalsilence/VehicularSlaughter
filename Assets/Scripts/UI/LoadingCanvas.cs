using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(RunLoadingScreen))]
public sealed class LoadingCanvas : MenuCanvas
{
    public CanvasGroup fade;
    public Image[] segments;
}
