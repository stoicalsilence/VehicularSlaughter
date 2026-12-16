using UnityEngine;
using UnityEngine.UI;

public sealed class GamepadSettingsCanvas : MonoBehaviour
{
    public Slider horizontalSensitivity, verticalSensitivity, movementDeadZone, lookDeadZone;
    public SalvageMenuButton invertStickY, swapSticks;
}
