using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RequisitionTerminal : MonoBehaviour
{
    private static readonly List<RequisitionTerminal> active = new List<RequisitionTerminal>();

    [SerializeField, Min(.1f)] private float interactionDistance = 6f;
    [SerializeField, Min(1)] private int firstRerollCost = 2;
    [SerializeField, Min(0)] private int costIncrease = 1;
    [SerializeField] private HUDCompassMarker marker;
    [SerializeField] private GameObject displayLights;
    [SerializeField] private Collider uprightCollider;
    [SerializeField] private Animator animator;
    [Tooltip("Overrides the Leave state. The last pose holds after the terminal shuts down.")]
    [SerializeField] private AnimationClip leaveAnimation;

    private int rerolls;
    private bool consumed;
    private AnimatorOverrideController leaveController;
    internal ItemDefinition[] Offers { get; private set; }
    internal int Cost => firstRerollCost + rerolls * costIncrease;
    internal bool CanReroll { get; private set; }

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);
    private void OnDestroy()
    {
        if (leaveController != null) Destroy(leaveController);
    }

    internal static RequisitionTerminal Closest(Vector3 position, out float distanceSquared)
    {
        RequisitionTerminal closest = null;
        distanceSquared = float.PositiveInfinity;
        foreach (var terminal in active)
        {
            if (terminal.consumed) continue;
            float distance = (terminal.transform.position - position).sqrMagnitude;
            if (distance > terminal.interactionDistance * terminal.interactionDistance || distance >= distanceSquared)
                continue;
            closest = terminal;
            distanceSquared = distance;
        }
        return closest;
    }

    internal bool TryOpen(PlayerInventory inventory)
    {
        if (consumed || !isActiveAndEnabled) return false;
        if (Offers != null) return true;
        Offers = inventory.RollRequisition(null, out bool alternatives);
        CanReroll = alternatives;
        return Offers != null;
    }

    internal bool TryReroll(PlayerInventory inventory, PlayerLevelSystem levels)
    {
        if (consumed || !isActiveAndEnabled || !CanReroll || levels.BankedLevels < Cost) return false;
        var next = inventory.RollRequisition(Offers, out bool alternatives);
        if (next == null || !levels.TrySpendLevels(Cost)) return false;
        rerolls++;
        Offers = next;
        CanReroll = alternatives;
        return true;
    }

    // Clip and volume are set on the Leave animation events.
    private void PlayLeaveSound(AnimationEvent cue)
    {
        var clip = cue.objectReferenceParameter as AudioClip;
        if (clip != null) AudioManager.Play2D(clip, cue.floatParameter);
    }

    internal bool TryClaim(int index, PlayerInventory inventory)
    {
        if (consumed || !isActiveAndEnabled || Offers == null || index < 0 || index >= Offers.Length ||
            !inventory.CollectItem(Offers[index])) return false;

        consumed = true;
        if (marker != null) marker.SetVisible(false);
        if (displayLights != null) displayLights.SetActive(false);
        if (uprightCollider != null) uprightCollider.enabled = false;
        if (animator != null)
        {
            if (leaveAnimation != null)
            {
                leaveController = new AnimatorOverrideController(animator.runtimeAnimatorController);
                leaveController["Leave"] = leaveAnimation;
                animator.runtimeAnimatorController = leaveController;
            }
            animator.CrossFadeInFixedTime("Leave", .1f);
        }
        return true;
    }
}
