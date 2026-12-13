# Player weapon profiles

Select the player in `Scenes/testsce.unity`. On `PlayerGun`, choose **Starting Weapon Profile**:

- **Deagle** preserves the previous weapon stats, sounds, animations and effects: 7 rounds, 10 damage, 4 shots per second, 2.2-second reload.
- **MP5** uses the MP5 rig, clips and sounds: 30 rounds, 5 damage, 12 shots per second, 3.5-second reload. These are starting balance values and can be edited on the asset.

The profile is copied once in `PlayerGun.Awake`. Items and level rewards continue changing `PlayerStats` during the run, without modifying the profile asset. Changing the Inspector profile during Play Mode does not switch weapons. Leaving the profile empty uses the original scene settings.

## Adding a weapon

1. Use **Create / Weapons / Player Gun Profile**, or duplicate an existing profile.
2. Set its starting stats, controller, idle/shoot/reload clips, sounds, casing prefab and visual settings. Controller state names must match the clip names. Set the reload state's Speed Multiplier to the profile's float parameter (normally `ReloadSpeed`), and set Reload Animation Reference Duration to the clip's original duration.
3. Add the arms rig beneath the player's first-person camera. Add an entry to `PlayerGun / Weapon Viewmodels`, assigning the profile, arms Animator, muzzle Transform, muzzle flash GameObject and casing eject Transform. Attachment points should be under the active animated weapon, so they follow its motion.
4. Put `WeaponAnimationEvents` on the Animator object. `PlayerGun` also adds and binds it at startup if missing. Reload clips call `PlayReloadSound`, `PlayMagazineOutSound`, `PlayMagazineInSound`, `PlayBoltActionSound` or `PlayShellInsertSound` at the appropriate frames. The MP5's existing `PlayShellInsertSound` event plays its charging-handle-back sound.
5. Select the profile in Starting Weapon Profile before playing. The selected rig is enabled and other registered rigs are disabled at startup. The radio automatically uses the selected rig.

A future pre-run selector can call `PlayerGun.SetStartingWeapon(profile)` before the player's `Awake`, for example while its GameObject is inactive. It returns false once ammo has initialized. Menu UI and persistence are not implemented here.

## Kar98k animation authoring

`Kar98k.asset` is an unfinished authoring profile, with placeholder balance values. It references the existing idle and `Kar98KFullReload` clips. The latter currently ends with the bolt open, so it is assigned to **Bolt Action / Open**. Existing scene selection and animations are preserved.

Author these separate clips on `Kar98kArms` (arms and rifle together):

| Slot | Start and end pose | Purpose |
| --- | --- | --- |
| Shoot Anim | Ready -> recoil -> ready hand position | Discharge only, no bolt movement |
| Cycle | Ready -> open/extract -> close -> ready | Automatic bolt cycle after a shot |
| Open | Ready -> bolt open, hands ready to load | Enter reload once |
| Insert Clip | Loading pose -> seat five rounds/remove clip -> same loading pose | Repeat for each five missing rounds |
| Insert Round | Loading pose -> seat one round -> same loading pose | Repeat for the remainder |
| Close | Loading pose -> bolt closed -> ready | Exit reload once |

The Open end pose, both insertion boundaries, and Close start pose must match. Make clips non-looping except Idle, key the bolt in every relevant clip, and animate stripper-clip visibility in the insertion clip. Avoid automatic controller transitions: gameplay selects the next state. Use the profile Inspector's **Add missing clip states to controller** button after assigning new clips. All staged states should have speed 1 and no speed multiplier.

Example: with capacity 12 and zero loaded, play Open, Clip, Clip, Round, Round, Close. With capacity 12 and eight loaded, insert four singles. Selection depends on **missing rounds**, not reserve ammo. This project currently has unlimited reserve ammunition. A future finite reserve system must limit both clip selection and ammo commits by the reserve available.

Add `InsertAmmo` events at the seating frame of both insertion clips and `EjectCasing` at extraction in Cycle/Open. Sound events remain separate (`PlayBoltActionSound`, `PlayShellInsertSound`, etc.). Ammo and spent cases are committed once per stage; configurable timing fallbacks keep unfinished clips functional. Place events before their fallback fractions, or set those fractions to 1 to let events drive the timing with a stage-end safety fallback. Missing clips use placeholder timers and cannot show the missing movement.

Firing queues reload until recoil is finished. An empty last shot goes directly into reload Open instead of cycling closed and immediately reopening. Reload during Cycle waits for Cycle to finish. Fire during reload requests a stop after the current insertion, then Close; press fire again once ready (holding fire works for automatic profiles). Interruptions from radio/vehicle keep seated rounds, discard unfinished inserts, and preserve a pending bolt cycle after a shot. The ammo counter includes the chamber; separate live-round ejection/chamber bookkeeping is intentionally simplified.

`Reload Duration` is the full empty reload at `Reference Capacity` (five). Each stage scales by the same reload-speed factor; capacity upgrades add more insertions and time. Fire rate scales recoil plus Cycle together, and no new shot can interrupt them.

To try the rifle, add a third Weapon Viewmodels entry to the scene's PlayerGun for `Kar98k.asset` and the `Kar98kArms` Animator, assign its muzzle/flash/ejection points, then select that starting profile. Finish the missing clips and sounds first for a complete visual result; the profile Inspector flags unassigned clips. Existing MP5/Deagle profiles keep their original reload behavior.
