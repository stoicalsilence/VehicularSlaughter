using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using static SalvageMenuLayout;

[DisallowMultipleComponent]
public sealed class MainMenuStart : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;
    private bool starting;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var start = AddButton("Start run", 56, Brass, Gold, StartRun);
        AddButton("Quit to Desktop", 308, Surface, Edge, PauseMenu.QuitApplication);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(start.gameObject);
    }

    private SalvageMenuButton AddButton(string caption, float x, Color fill, Color edge, UnityAction activate)
    {
        var plate = Plate((RectTransform)transform, caption, x, 154, 240, 56, fill, edge, edge, 7);
        plate.raycastTarget = true;
        var label = Box(plate.rectTransform, "Label", 17, 0, 206, 56).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.text = caption;
        label.fontSize = 25;
        label.color = Paper;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
        var button = plate.gameObject.AddComponent<SalvageMenuButton>();
        button.Style(plate, label, fill, edge);
        button.onClick.AddListener(activate);
        return button;
    }

    private void StartRun()
    {
        if (starting) return;
        starting = true;
        SceneManager.LoadScene("testsce");
    }
}
