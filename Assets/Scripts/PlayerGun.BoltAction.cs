using UnityEngine;

public sealed partial class PlayerGun
{
    private enum BoltStage { Idle, ShotRecovery, Cycle, Open, InsertClip, InsertRound, Close }
    private BoltStage boltStage;
    private float boltStageStart, boltStageDuration, boltReloadStart, boltReloadDuration, boltReloadScale;
    private bool boltReloadRequested, boltStopReload, boltNeedsCycle, boltSpentCasing;
    private bool boltInsertCommitted;
    private int boltInsertCount;

    private bool UsesBoltAction => boltAction != null && boltAction.enabled;
    private float BoltReloadProgress => isReloading
        ? Mathf.Clamp01(((reloadPaused ? pausedAt : Time.time) - boltReloadStart) / Mathf.Max(.01f, boltReloadDuration)) : 0f;

    private static float BoltClipDuration(AnimationClip clip, float fallback)
    {
        return Mathf.Max(.01f, clip != null ? clip.length : fallback);
    }

    private void BeginBoltShot()
    {
        boltNeedsCycle = true;
        boltSpentCasing = true;
        // Fire rate upgrades accelerate the complete recoil + cycle, without allowing
        // another shot to restart an unfinished cycle.
        float recovery = BoltClipDuration(shootAnim, boltAction.shotRecoveryDuration);
        float cycle = BoltClipDuration(boltAction.cycle, boltAction.cycleDuration);
        float interval = 1f / Mathf.Max(.01f, fireRate);
        boltStage = BoltStage.ShotRecovery;
        boltStageStart = Time.time;
        boltStageDuration = interval * recovery / (recovery + cycle);
        PlayBoltClip(shootAnim, boltStageDuration);
    }

    // Called before normal firing. Deadlines use scaled game time, so pause freezes
    // animation, ammo commits and the reload meter together.
    private bool UpdateBoltAction()
    {
        if (boltStage == BoltStage.Idle)
        {
            if (!boltNeedsCycle) return false;
            StartBoltStage(BoltStage.Cycle);
        }

        if (mount == null && isReloading && GameInput.Down(GameAction.Fire))
            boltStopReload = true;

        float progress = (Time.time - boltStageStart) / Mathf.Max(.01f, boltStageDuration);
        if ((boltStage == BoltStage.Cycle || boltStage == BoltStage.Open) && progress >= boltAction.ejectFraction)
            AnimationEvent_EjectBoltCasing();
        if (IsBoltInsertStage && progress >= boltAction.insertCommitFraction)
            AnimationEvent_InsertBoltAmmo();
        if (progress < 1f) return true;

        switch (boltStage)
        {
            case BoltStage.ShotRecovery:
                // Finish at the shot deadline even if recoil ended between frames.
                StartBoltStage(BoltStage.Cycle, Mathf.Max(.01f, nextShotTime - Time.time));
                break;
            case BoltStage.Cycle:
                boltNeedsCycle = false;
                if (boltReloadRequested || (currentAmmo <= 0 && reloadAutomaticallyWhenEmpty)) StartBoltReload();
                else FinishBoltAction();
                break;
            case BoltStage.Open:
                SelectBoltInsertion();
                break;
            case BoltStage.InsertClip:
            case BoltStage.InsertRound:
                AnimationEvent_InsertBoltAmmo();
                SelectBoltInsertion();
                break;
            case BoltStage.Close:
                boltNeedsCycle = false;
                isReloading = false;
                FinishBoltAction();
                break;
        }
        return boltStage != BoltStage.Idle;
    }

    private bool IsBoltInsertStage => boltStage == BoltStage.InsertClip || boltStage == BoltStage.InsertRound;

    private void RequestBoltReload()
    {
        if (boltStage == BoltStage.Idle) StartBoltReload();
        else boltReloadRequested = true;
    }

    private void StartBoltReload()
    {
        boltReloadRequested = false;
        boltStopReload = false;
        if (mount != null) mount.PlayMountedReload();
        isReloading = true;
        boltReloadScale = Mathf.Max(.01f, reloadDuration) /
            NominalBoltReloadDuration(Mathf.Max(1, boltAction.referenceCapacity));
        boltReloadStart = Time.time;
        boltReloadDuration = NominalBoltReloadDuration(Mathf.Max(0, magazineSize - currentAmmo)) * boltReloadScale;
        StartBoltStage(BoltStage.Open);
    }

    // Preserve the fraction of the current insertion when the rack changes reload speed.
    private void RetimeBoltReload()
    {
        float scale = Mathf.Max(.01f, reloadDuration) /
            NominalBoltReloadDuration(Mathf.Max(1, boltAction.referenceCapacity));
        if (Mathf.Approximately(scale, boltReloadScale)) return;
        float ratio = scale / boltReloadScale;
        boltStageStart = Time.time - (Time.time - boltStageStart) * ratio;
        boltReloadStart = Time.time - (Time.time - boltReloadStart) * ratio;
        boltStageDuration *= ratio;
        boltReloadDuration *= ratio;
        boltReloadScale = scale;
    }

    private float NominalBoltReloadDuration(int missing)
    {
        int size = Mathf.Max(1, boltAction.roundsPerClip);
        return BoltClipDuration(boltAction.open, boltAction.openDuration) +
            missing / size * BoltClipDuration(boltAction.insertClip, boltAction.insertClipDuration) +
            missing % size * BoltClipDuration(boltAction.insertRound, boltAction.insertRoundDuration) +
            BoltClipDuration(boltAction.close, boltAction.closeDuration);
    }

    private void SelectBoltInsertion()
    {
        int missing = Mathf.Max(0, magazineSize - currentAmmo);
        if (missing == 0 || (boltStopReload && currentAmmo > 0))
        {
            StartBoltStage(BoltStage.Close);
            return;
        }
        boltInsertCount = missing >= Mathf.Max(1, boltAction.roundsPerClip)
            ? Mathf.Max(1, boltAction.roundsPerClip) : 1;
        boltInsertCommitted = false;
        StartBoltStage(boltInsertCount > 1 ? BoltStage.InsertClip : BoltStage.InsertRound);
    }

    private void StartBoltStage(BoltStage stage, float remainingCycleTime = 0f)
    {
        boltStage = stage;
        boltStageStart = Time.time;
        AnimationClip clip;
        float fallback;
        switch (stage)
        {
            case BoltStage.Cycle: clip = boltAction.cycle; fallback = boltAction.cycleDuration; break;
            case BoltStage.Open: clip = boltAction.open; fallback = boltAction.openDuration; break;
            case BoltStage.InsertClip: clip = boltAction.insertClip; fallback = boltAction.insertClipDuration; break;
            case BoltStage.InsertRound: clip = boltAction.insertRound; fallback = boltAction.insertRoundDuration; break;
            default: clip = boltAction.close; fallback = boltAction.closeDuration; break;
        }
        boltStageDuration = BoltClipDuration(clip, fallback);
        if (remainingCycleTime > 0f)
            boltStageDuration = remainingCycleTime;
        else if (stage == BoltStage.Cycle)
        {
            float recovery = BoltClipDuration(shootAnim, boltAction.shotRecoveryDuration);
            boltStageDuration = (1f / Mathf.Max(.01f, fireRate)) * boltStageDuration / (recovery + boltStageDuration);
        }
        else boltStageDuration *= boltReloadScale;
        PlayBoltClip(clip, boltStageDuration);
    }

    private void PlayBoltClip(AnimationClip clip, float duration)
    {
        RestoreAnimatorSpeed();
        if (clip == null || weaponAnimator == null || weaponAnimator.runtimeAnimatorController == null) return;
        if (animatorLayer < 0 || animatorLayer >= weaponAnimator.layerCount) return;
        int state = Animator.StringToHash(clip.name);
        if (!CanAnimate(weaponAnimator.HasState(animatorLayer, state))) return;
        // All staged states are authored at speed 1. No speed parameter or transitions
        // are needed; gameplay owns branching and each state's effective duration.
        weaponAnimator.speed = originalAnimatorSpeed * clip.length / Mathf.Max(.01f, duration);
        usingAnimatorSpeedFallback = true;
        weaponAnimator.CrossFadeInFixedTime(state, Mathf.Clamp(animationBlendTime, 0f, clip.length * .25f), animatorLayer, 0f);
    }

    private void FinishBoltAction()
    {
        boltStage = BoltStage.Idle;
        boltReloadRequested = false;
        PlayIdleAnimation();
    }

    private void CancelBoltAction()
    {
        // Inserted rounds survive interruptions. A shot interrupted before cycling
        // still needs a cycle on return; spent cases can only be ejected once.
        boltStage = BoltStage.Idle;
        boltReloadRequested = false;
        boltStopReload = false;
        RestoreAnimatorSpeed();
    }

    public void AnimationEvent_EjectBoltCasing()
    {
        if (!UsesBoltAction || !isActiveAndEnabled || !CanUseWeapon || !boltSpentCasing ||
            (boltStage != BoltStage.Cycle && boltStage != BoltStage.Open)) return;
        boltSpentCasing = false;
        EjectCasing();
    }

    public void AnimationEvent_InsertBoltAmmo()
    {
        if (!UsesBoltAction || !isActiveAndEnabled || (mount == null && !CanUseWeapon) || !isReloading ||
            !IsBoltInsertStage || boltInsertCommitted) return;
        boltInsertCommitted = true;
        currentAmmo = Mathf.Min(Mathf.Max(1, magazineSize), currentAmmo + boltInsertCount);
    }
}
