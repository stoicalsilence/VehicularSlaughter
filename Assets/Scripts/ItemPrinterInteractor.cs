using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

[DefaultExecutionOrder(-250), DisallowMultipleComponent]
public sealed class ItemPrinterInteractor : MonoBehaviour, IWorldInteraction
{
    [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private PlayerLevelSystem levels;
    [SerializeField] private WorldInteractionPrompt prompt;
    [SerializeField] private PauseMenu pauseMenu;

    private ItemPrinter printer;
    private PrinterCanvas view;
    private SalvageMenuLayout layout;
    private float oldScale, readyAt;
    private CursorLockMode oldLock;
    private bool oldVisible, closing;
    private GameObject oldSelection;

    private void Update()
    {
        if (layout != null)
        {
            if (view == null || printer == null || !printer.isActiveAndEnabled || RunDeathSequence.Active)
            {
                Close();
                return;
            }
            // Consume mapped gameplay actions (including vehicle exit) while browsing.
            bool cancel = Input.GetKeyDown(KeyCode.Escape) || Input.GetButtonDown("Cancel") || GameInput.Down(GameAction.Pause);
            GameInput.SuppressThisFrame();
            if (closing) return;
            layout.Animate(Time.unscaledDeltaTime);
            if (cancel) Decline();
            else view.Browse();
            return;
        }

        if (Time.timeScale <= 0f || RunDeathSequence.Active) return;
        Vector3 position = vehicleInteractor.IsInVehicle && vehicleInteractor.currentCarController != null
            ? vehicleInteractor.currentCarController.transform.position : transform.position;
        printer = ItemPrinter.Closest(position, out float distance);
        if (printer != null)
            prompt.Offer(this, distance, GameInput.PrimaryKey(GameAction.WorldInteract));
    }

    public void PresentInteraction(WorldInteractionPrompt panel, bool newlySelected, bool pressed)
    {
        if (printer == null || printer.Remaining == 0 || layout != null) return;
        if (newlySelected)
        {
            panel.Configure("3D Fabricator", "", SalvageMenuLayout.Cyan, "Duplicate an item",
                GameInput.PrimaryKey(GameAction.WorldInteract), true);
            panel.Rows("", "", "", "");
        }
        if (!pressed || Time.timeScale <= 0f || inventory.IsOpen) return;

        layout = pauseMenu.CreateLayout();
        oldScale = Time.timeScale;
        oldLock = Cursor.lockState;
        oldVisible = Cursor.visible;
        oldSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        view = layout.Begin(layout.Screens.printer);
        view.Open(layout, printer, inventory, levels, Confirm, Decline);
        readyAt = Time.unscaledTime + .2f;
    }

    private void Confirm()
    {
        if (closing || Time.unscaledTime < readyAt || view.Selected == null) return;
        if (!printer.TryPrint(view.Selected, inventory, levels)) return;

        view.Printed();
        if (inventory.takeItemSound != null) AudioManager.Play2D(inventory.takeItemSound, .8f);
        BeginClose(.32f);
    }

    private void Decline()
    {
        if (!closing) BeginClose(0f);
    }

    private void BeginClose(float hold)
    {
        closing = true;
        view.page.interactable = false;
        view.page.DOFade(0f, .12f).SetDelay(hold).SetUpdate(true).OnComplete(Close);
    }

    private void OnDisable() => Close();

    private void Close()
    {
        if (layout == null) return;
        if (view != null) view.page.DOKill();
        layout.Dispose();
        layout = null;
        view = null;
        closing = false;
        Time.timeScale = oldScale;
        Cursor.lockState = oldLock;
        Cursor.visible = oldVisible;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(oldSelection);
    }
}
