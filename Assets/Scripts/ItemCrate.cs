using UnityEngine;

[DisallowMultipleComponent]
public sealed class ItemCrate : MonoBehaviour
{
    private PlayerInventory playerInventory;
    private bool hasOpened;
    private float nextAttempt;

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.layer == 6 || collision.gameObject.layer == 8)
            TryCollect();
    }

    internal void TryCollect(PlayerInventory inventory = null)
    {
        // A ground probe and a collision can report the same contact. Only
        // consume the crate once the inventory has actually accepted it.
        if (hasOpened || Time.time < nextAttempt) return;
        if (inventory) playerInventory = inventory;
        if (!playerInventory) playerInventory = FindObjectOfType<PlayerInventory>();
        nextAttempt = Time.time + .12f;
        hasOpened = playerInventory && playerInventory.TryOpenCrate(this);
    }

    public void CompleteChoice()
    {
        Destroy(gameObject);
    }
}
