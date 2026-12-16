using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))]
public abstract class MenuCanvas : MonoBehaviour
{
    public Image backdrop;
    public CanvasGroup page;
}
