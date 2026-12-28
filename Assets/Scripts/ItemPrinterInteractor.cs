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
    private RequisitionTerminal terminal;
    private RequisitionCanvas requisition;
    private bool showingTerminal;
    private MenuCanvas Current => requisition != null ? (MenuCanvas)requisition : view;
    private SalvageMenuLayout layout;
    private float oldScale, readyAt;
    private CursorLockMode oldLock;
    private bool oldVisible, closing;
    private GameObject oldSelection;

    private void Update()
    {
        if (layout != null)
        {
            bool missing = requisition != null
                ? terminal == null || !terminal.isActiveAndEnabled
                : view == null || printer == null || !printer.isActiveAndEnabled;
            if (missing || RunDeathSequence.Active)
            {
                Close();
                return;
            }
            // Consume mapped gameplay actions (including vehicle exit) while browsing.
            bool cancel = Input.GetKeyDown(KeyCode.Escape) || Input.GetButtonDown("Cancel") || GameInput.Down(GameAction.Pause);
            GameInput.SuppressThisFrame();
            if (closing) return;
            layout.Animate(Time.unscaledDeltaTime);
            if (requisition != null) requisition.Browse();
            else if (cancel) Decline();
            else view.Browse();
            return;
        }

        if (Time.timeScale <= 0f || RunDeathSequence.Active) return;
        Vector3 position = vehicleInteractor.IsInVehicle && vehicleInteractor.currentCarController != null
            ? vehicleInteractor.currentCarController.transform.position : transform.position;
        printer = ItemPrinter.Closest(position, out float distance);
        terminal = RequisitionTerminal.Closest(position, out float terminalDistance);
        if (distance <= terminalDistance) terminal = null;
        if (printer != null || terminal != null)
            prompt.Offer(this, Mathf.Min(distance, terminalDistance), GameInput.PrimaryKey(GameAction.WorldInteract));
    }

    public void PresentInteraction(WorldInteractionPrompt panel, bool newlySelected, bool pressed)
    {
        if (layout != null || (terminal == null && (printer == null || printer.Remaining == 0))) return;
        if (newlySelected || showingTerminal != (terminal != null))
        {
            showingTerminal = terminal != null;
            panel.Configure(showingTerminal ? "Requisition Terminal" : "3D Fabricator", "", SalvageMenuLayout.Cyan,
                showingTerminal ? "Choose an item" : "Duplicate an item",
                GameInput.PrimaryKey(GameAction.WorldInteract), true);
            panel.Rows("", "", "", "");
        }
        if (!pressed || Time.timeScale <= 0f || inventory.IsOpen) return;
        if (terminal != null && !terminal.TryOpen(inventory))
        {
            panel.Configure("Requisition Terminal", "", SalvageMenuLayout.Muted, "No items available",
                GameInput.PrimaryKey(GameAction.WorldInteract), false);
            return;
        }

        layout = pauseMenu.CreateLayout();
        oldScale = Time.timeScale;
        oldLock = Cursor.lockState;
        oldVisible = Cursor.visible;
        oldSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (terminal != null)
        {
            requisition = layout.Begin(layout.Screens.requisition);
            requisition.Open(layout, terminal, inventory, levels, () => BeginClose(.32f));
            return;
        }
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
        Current.page.interactable = false;
        Current.page.DOFade(0f, .12f).SetDelay(hold).SetUpdate(true).OnComplete(Close);
    }

    private void OnDisable() => Close();

    private void Close()
    {
        if (layout == null) return;
        if (Current != null) Current.page.DOKill();
        if (requisition != null) ItemPortraits.StopReveal();
        layout.Dispose();
        layout = null;
        view = null;
        requisition = null;
        closing = false;
        Time.timeScale = oldScale;
        Cursor.lockState = oldLock;
        Cursor.visible = oldVisible;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(oldSelection);
    }
}
